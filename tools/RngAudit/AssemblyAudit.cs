using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

namespace HskLab.RngAudit;

public sealed record RngFinding(string Category, int RootToken, IReadOnlyList<string> CallChain,
    IReadOnlyList<string> LocalConditions, IReadOnlyList<string> TickCallers, bool HasRandScopeOnPath);

public static class AssemblyAudit
{
    private static readonly Dictionary<ushort, OpCode> Opcodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(field => field.FieldType == typeof(OpCode)).Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(code => unchecked((ushort)code.Value));

    private static readonly Regex Visual = new("Draw|Render|Mote|Fleck|Smoke|Splash|Particle|Visual|Graphic|Effecter|Portrait", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Audio = new("Sound|Audio|Sustainer|PlayOneShot", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private sealed record Call(string Type, string Name, MethodDefinitionHandle Method)
    {
        public override string ToString() => $"{Type}.{Name}";
    }

    private sealed record Method(MethodDefinitionHandle Handle, string Type, string Name, IReadOnlyList<Call> Calls)
    {
        public string FullName => $"{Type}.{Name}";
    }

    public static IReadOnlyList<RngFinding> Scan(string path, bool includeOtherMethods = false)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata)
            throw new BadImageFormatException($"{Path.GetFileName(path)} has no managed metadata.");
        var metadata = pe.GetMetadataReader();
        var methods = metadata.MethodDefinitions.Select(handle => ReadMethod(pe, metadata, handle))
            .ToDictionary(method => method.Handle);

        var incoming = methods.Values.SelectMany(method => method.Calls.Where(call => !call.Method.IsNil)
            .Select(call => (Target: call.Method, Caller: method.Handle))).ToLookup(edge => edge.Target, edge => edge.Caller);

        var findings = new List<RngFinding>();
        foreach (var root in methods.Values.OrderBy(method => method.FullName, StringComparer.Ordinal))
        {
            string category = Classify(root);
            if (!includeOtherMethods && category == "Other")
                continue;

            var seen = new HashSet<MethodDefinitionHandle> { root.Handle };
            var reported = new HashSet<(MethodDefinitionHandle, string)>();
            string[]? tickCallers = null;
            var queue = new Queue<Method[]>();
            queue.Enqueue(new[] { root });
            while (queue.Count > 0)
            {
                var pathToMethod = queue.Dequeue();
                var current = pathToMethod[^1];
                foreach (var call in current.Calls)
                {
                    if (IsRandom(call) && reported.Add((current.Handle, call.ToString())))
                    {
                        var local = pathToMethod.SelectMany(method => method.Calls).Where(IsLocalCondition)
                            .Select(condition => condition.ToString()).Distinct(StringComparer.Ordinal).OrderBy(name => name, StringComparer.Ordinal).ToArray();
                        findings.Add(new RngFinding(category, MetadataTokens.GetToken(root.Handle),
                            pathToMethod.Select(method => method.FullName).Append(call.ToString()).ToArray(), local,
                            tickCallers ??= TickCallers(root.Handle, methods, incoming),
                            pathToMethod.Any(method => HasRandScope(method.Calls))));
                    }
                    if (!call.Method.IsNil && seen.Add(call.Method))
                        queue.Enqueue(pathToMethod.Append(methods[call.Method]).ToArray());
                }
            }
        }
        return findings;
    }

    private static string[] TickCallers(MethodDefinitionHandle root, Dictionary<MethodDefinitionHandle, Method> methods,
        ILookup<MethodDefinitionHandle, MethodDefinitionHandle> incoming)
    {
        var seen = new HashSet<MethodDefinitionHandle> { root };
        var queue = new Queue<MethodDefinitionHandle>();
        var callers = new List<string>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            var target = queue.Dequeue();
            var method = methods[target];
            if (method.Name.Contains("Tick", StringComparison.Ordinal) || method.Name is "SpawnSetup" or "Impact")
                callers.Add(method.FullName);
            foreach (var caller in incoming[target])
                if (seen.Add(caller))
                    queue.Enqueue(caller);
        }
        return callers.Distinct(StringComparer.Ordinal).OrderBy(name => name, StringComparer.Ordinal).ToArray();
    }

    private static string Classify(Method method)
    {
        if (Audio.IsMatch(method.FullName) || method.Calls.Any(call =>
            call.Type is "Verse.Sound.SoundStarter" or "UnityEngine.AudioSource" or "Verse.Sound.Sustainer"))
            return "Audio";
        if (Visual.IsMatch(method.FullName) || method.Calls.Any(call =>
            call.Type is "Verse.FleckMaker" or "Verse.MoteMaker" or "UnityEngine.Graphics"))
            return "Visual";
        return "Other";
    }

    private static bool HasRandScope(IReadOnlyList<Call> calls) => calls.Any(call => call.Type == "Verse.Rand" && call.Name == "PushState")
        && calls.Any(call => call.Type == "Verse.Rand" && call.Name == "PopState");

    private static bool IsRandom(Call call)
    {
        if (call.Type is "Verse.Rand" or "UnityEngine.Random")
        {
            return call.Name is not ("PushState" or "PopState" or "get_StateCompressed" or "set_StateCompressed"
                or "set_Seed" or "get_state" or "set_state" or "InitState");
        }
        if (call.Type == "System.Random")
            return call.Name.StartsWith("Next", StringComparison.Ordinal);

        return (call.Type.StartsWith("Verse.", StringComparison.Ordinal) || call.Type.StartsWith("RimWorld.", StringComparison.Ordinal))
            && (call.Name.Contains("RandomElement", StringComparison.Ordinal)
                || call.Name is "get_RandomInRange" or "InRandomOrder" or "RoundRandom"
                    or "RandomHorizontalVector" or "RandomHorizontalOffset" or "get_RandomCell");
    }

    private static bool IsLocalCondition(Call call) => call.Name is "ShouldSpawnMotesAt" or "ShouldSpawnMotesAtIntVec"
        or "get_CurrentViewRect" or "get_CameraDriver" or "get_CurrentMap" or "get_realtimeSinceStartup"
        or "get_IsPlaying" or "get_gameObjectCreated";

    private static Method ReadMethod(PEReader pe, MetadataReader metadata, MethodDefinitionHandle handle)
    {
        var definition = metadata.GetMethodDefinition(handle);
        var calls = new List<Call>();
        if (definition.RelativeVirtualAddress != 0)
        {
            var il = pe.GetMethodBody(definition.RelativeVirtualAddress).GetILReader();
            while (il.RemainingBytes > 0)
            {
                ushort value = il.ReadByte();
                if (value == 0xFE)
                    value = (ushort)(0xFE00 | il.ReadByte());
                var opcode = Opcodes[value];
                if (opcode.OperandType == OperandType.InlineMethod)
                {
                    var called = ResolveCall(metadata, MetadataTokens.EntityHandle(il.ReadInt32()));
                    if (called != null)
                        calls.Add(called);
                }
                else
                {
                    int size = OperandSize(ref il, opcode.OperandType);
                    il.Offset += size;
                }
            }
        }
        return new Method(handle, TypeName(metadata, definition.GetDeclaringType()), metadata.GetString(definition.Name), calls);
    }

    private static int OperandSize(ref BlobReader il, OperandType type) => type switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        OperandType.InlineSwitch => checked(il.ReadInt32() * 4),
        _ => 4
    };

    private static Call? ResolveCall(MetadataReader metadata, EntityHandle handle)
    {
        if (handle.Kind == HandleKind.MethodSpecification)
            handle = metadata.GetMethodSpecification((MethodSpecificationHandle)handle).Method;
        if (handle.Kind == HandleKind.MethodDefinition)
        {
            var method = metadata.GetMethodDefinition((MethodDefinitionHandle)handle);
            return new Call(TypeName(metadata, method.GetDeclaringType()), metadata.GetString(method.Name), (MethodDefinitionHandle)handle);
        }
        if (handle.Kind == HandleKind.MemberReference)
        {
            var member = metadata.GetMemberReference((MemberReferenceHandle)handle);
            return new Call(TypeName(metadata, member.Parent), metadata.GetString(member.Name), default);
        }
        return null;
    }

    private static string TypeName(MetadataReader metadata, EntityHandle handle)
    {
        if (handle.Kind == HandleKind.TypeDefinition)
        {
            var type = metadata.GetTypeDefinition((TypeDefinitionHandle)handle);
            return type.IsNested ? TypeName(metadata, type.GetDeclaringType()) + "+" + metadata.GetString(type.Name)
                : JoinTypeName(metadata.GetString(type.Namespace), metadata.GetString(type.Name));
        }
        if (handle.Kind == HandleKind.TypeReference)
        {
            var type = metadata.GetTypeReference((TypeReferenceHandle)handle);
            return type.ResolutionScope.Kind == HandleKind.TypeReference
                ? TypeName(metadata, type.ResolutionScope) + "+" + metadata.GetString(type.Name)
                : JoinTypeName(metadata.GetString(type.Namespace), metadata.GetString(type.Name));
        }
        return $"<{handle.Kind}>";
    }

    private static string JoinTypeName(string ns, string name) => ns.Length == 0 ? name : $"{ns}.{name}";
}
