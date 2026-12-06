using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

namespace HskLab.RngAudit;

public sealed record RngFinding(string Category, int RootToken, IReadOnlyList<string> CallChain,
    IReadOnlyList<string> LocalConditions, IReadOnlyList<string> TickCallers, bool HasRandScopeOnPath)
{
    public string PackageId { get; init; } = "";
    public string AssemblyPath { get; init; } = "";
}

public static partial class AssemblyAudit
{
    private static readonly Dictionary<ushort, OpCode> Opcodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(field => field.FieldType == typeof(OpCode)).Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(code => unchecked((ushort)code.Value));

    private static readonly Regex Visual = new("Draw|Render|Mote|Fleck|Smoke|Splash|Particle|Visual|Graphic|Effecter|Portrait", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Audio = new("Sound|Audio|Sustainer|PlayOneShot", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private sealed record Call(string Type, string Name, MethodKey Target, string? ClosedType = null)
    {
        public override string ToString() => $"{ClosedType ?? Type}.{Name}";
    }

    private sealed record Method(AssemblyInput Input, MethodDefinitionHandle Handle, MethodKey Key,
        IReadOnlyList<Call> Calls, string? BaseType, MethodDetails? Details, IReadOnlyList<Instruction> PawnDefAccesses)
    {
        public string FullName => $"{Key.Type}.{Key.Name}";
    }

    private sealed record MethodKey(string Assembly, string Type, string Name, string Signature);
    internal sealed record AssemblyInput(string Path, string PackageId, bool ScanAsRoot = true);

    public static IReadOnlyList<RngFinding> Scan(string path, bool includeOtherMethods = false) =>
        FindRng(ReadAssembly(new AssemblyInput(path, ""), null, collectDetails: false), includeOtherMethods);

    internal static (IReadOnlyList<RngFinding> Rng, IReadOnlyList<DeterminismFinding> Determinism) ScanProfile(
        IReadOnlyList<AssemblyInput> inputs, bool includeOtherMethods, Action<string> warn, string? runPath = null)
    {
        var methods = inputs.SelectMany(input => ReadAssembly(input, warn, collectDetails: true)).ToArray();
        return (FindRng(methods, includeOtherMethods), FindDeterminism(methods, runPath));
    }

    private static IReadOnlyList<RngFinding> FindRng(Method[] methods, bool includeOtherMethods)
    {
        var byKey = methods.ToLookup(method => method.Key);
        Method? Resolve(Method caller, Call call)
        {
            return ResolveTarget(byKey, caller, call);
        }

        var outgoing = methods.ToDictionary(method => method, method => method.Calls
            .Select(call => (Call: call, Target: Resolve(method, call))).ToArray());
        var incoming = outgoing.SelectMany(entry => entry.Value.Where(edge => edge.Target != null)
            .Select(edge => (Target: edge.Target!, Caller: entry.Key)))
            .ToLookup(edge => edge.Target, edge => edge.Caller);
        var randomPaths = methods.Where(method => method.Calls.Any(IsRandom)).ToHashSet();
        var pending = new Queue<Method>(randomPaths);
        while (pending.TryDequeue(out var target))
            foreach (var caller in incoming[target])
                if (randomPaths.Add(caller))
                    pending.Enqueue(caller);

        var findings = new List<RngFinding>();
        foreach (var root in methods.Where(method => method.Input.ScanAsRoot && randomPaths.Contains(method))
                     .OrderBy(method => method.FullName, StringComparer.Ordinal))
        {
            string category = Classify(root);
            if (!includeOtherMethods && category == "Other")
                continue;

            var seen = new HashSet<Method> { root };
            var reported = new HashSet<(Method, string)>();
            string[]? tickCallers = null;
            var queue = new Queue<Method[]>();
            queue.Enqueue(new[] { root });
            while (queue.TryDequeue(out var path))
            {
                var current = path[^1];
                foreach (var (call, callee) in outgoing[current])
                {
                    if (IsRandom(call) && reported.Add((current, call.ToString())))
                    {
                        var local = path.SelectMany(method => method.Calls).Where(IsLocalCondition)
                            .Select(condition => condition.ToString()).Distinct(StringComparer.Ordinal).OrderBy(name => name, StringComparer.Ordinal).ToArray();
                        findings.Add(new RngFinding(category, MetadataTokens.GetToken(root.Handle),
                            path.Select(method => method.FullName).Append(call.ToString()).ToArray(), local,
                            tickCallers ??= TickCallers(root, incoming), path.Any(method => HasRandScope(method.Calls)))
                            { PackageId = root.Input.PackageId, AssemblyPath = root.Input.Path });
                    }
                    if (callee != null && randomPaths.Contains(callee) && seen.Add(callee))
                        queue.Enqueue(path.Append(callee).ToArray());
                }
            }
        }
        return findings;
    }

    private static string[] TickCallers(Method root, ILookup<Method, Method> incoming)
    {
        var seen = new HashSet<Method> { root };
        var queue = new Queue<Method>();
        var callers = new List<string>();
        queue.Enqueue(root);
        while (queue.TryDequeue(out var method))
        {
            if (method.Key.Name.Contains("Tick", StringComparison.Ordinal) || method.Key.Name is "SpawnSetup" or "Impact")
                callers.Add(method.FullName);
            foreach (var caller in incoming[method])
                if (seen.Add(caller))
                    queue.Enqueue(caller);
        }
        return callers.Distinct(StringComparer.Ordinal).OrderBy(name => name, StringComparer.Ordinal).ToArray();
    }

    private static Method? ResolveTarget(ILookup<MethodKey, Method> methods, Method caller, Call call)
    {
        var matches = methods[call.Target];
        return matches.FirstOrDefault(method => method.Input == caller.Input) ?? (matches.Count() == 1 ? matches.First() : null);
    }

    private static Method[] ReadAssembly(AssemblyInput input, Action<string>? warn, bool collectDetails)
    {
        using var stream = File.OpenRead(input.Path);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata)
        {
            var message = $"{input.Path} has no managed metadata.";
            if (warn == null)
                throw new BadImageFormatException(message);
            warn(message);
            return Array.Empty<Method>();
        }
        var metadata = pe.GetMetadataReader();
        var assembly = metadata.GetString(metadata.GetAssemblyDefinition().Name);
        var fieldCache = new Dictionary<EntityHandle, FieldUse?>();
        return metadata.MethodDefinitions.Select(handle => ReadMethod(pe, metadata, input, assembly, handle, collectDetails, fieldCache)).ToArray();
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
                    or "RandomHorizontalVector" or "RandomHorizontalOffset" or "get_RandomCell" or "AdjacentCells8WayRandomized");
    }

    private static bool IsLocalCondition(Call call) => call.Name is "ShouldSpawnMotesAt" or "ShouldSpawnMotesAtIntVec"
        or "get_CurrentViewRect" or "get_CameraDriver" or "get_CurrentMap" or "get_realtimeSinceStartup"
        or "get_IsPlaying" or "get_gameObjectCreated";

    private static Method ReadMethod(PEReader pe, MetadataReader metadata, AssemblyInput input, string assembly,
        MethodDefinitionHandle handle, bool collectDetails, Dictionary<EntityHandle, FieldUse?> fieldCache)
    {
        var definition = metadata.GetMethodDefinition(handle);
        var calls = new List<Call>();
        var instructions = collectDetails && input.ScanAsRoot ? new List<Instruction>() : null;
        List<Instruction>? pawnDefAccesses = null;
        bool hasExceptionHandlers = false;
        if (definition.RelativeVirtualAddress != 0)
        {
            var body = pe.GetMethodBody(definition.RelativeVirtualAddress);
            hasExceptionHandlers = body.ExceptionRegions.Length != 0;
            var il = body.GetILReader();
            while (il.RemainingBytes > 0)
            {
                int offset = il.Offset;
                ushort value = il.ReadByte();
                if (value == 0xFE)
                    value = (ushort)(0xFE00 | il.ReadByte());
                var opcode = Opcodes[value];
                if (opcode.OperandType == OperandType.InlineMethod)
                {
                    var called = ResolveCall(metadata, assembly, MetadataTokens.EntityHandle(il.ReadInt32()));
                    if (called != null)
                        calls.Add(called);
                    instructions?.Add(new Instruction(offset, opcode, Symbol: called));
                }
                else if (instructions != null || (collectDetails && opcode.OperandType == OperandType.InlineField))
                {
                    var instruction = ReadInstruction(metadata, assembly, fieldCache, offset, opcode, ref il);
                    instructions?.Add(instruction);
                    if (instruction.Symbol is FieldUse field && IsPawnGenerationDefField(field))
                        (pawnDefAccesses ??= new List<Instruction>()).Add(instruction);
                }
                else
                {
                    int size = OperandSize(ref il, opcode.OperandType);
                    il.Offset += size;
                }
            }
        }
        var declaringType = metadata.GetTypeDefinition(definition.GetDeclaringType());
        var baseHandle = declaringType.BaseType;
        string? baseType = collectDetails && !baseHandle.IsNil ? MemberOwner(metadata, assembly, baseHandle).Type : null;
        MethodDetails? details = instructions == null ? null : new(instructions,
            definition.GetCustomAttributes().Select(attribute => ResolveCall(metadata, assembly,
                metadata.GetCustomAttribute(attribute).Constructor)?.Type).OfType<string>().ToArray(),
            hasExceptionHandlers, (definition.Attributes & (MethodAttributes.Virtual | MethodAttributes.NewSlot)) == MethodAttributes.Virtual,
            (declaringType.Attributes & TypeAttributes.Abstract) != 0);
        return new Method(input, handle, DefinitionKey(metadata, assembly, definition), calls, baseType, details,
            pawnDefAccesses ?? (IReadOnlyList<Instruction>)Array.Empty<Instruction>());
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

    private static Call? ResolveCall(MetadataReader metadata, string assembly, EntityHandle handle)
    {
        if (handle.Kind == HandleKind.MethodSpecification)
            handle = metadata.GetMethodSpecification((MethodSpecificationHandle)handle).Method;
        if (handle.Kind == HandleKind.MethodDefinition)
        {
            var key = DefinitionKey(metadata, assembly, metadata.GetMethodDefinition((MethodDefinitionHandle)handle));
            return new Call(key.Type, key.Name, key);
        }
        if (handle.Kind != HandleKind.MemberReference)
            return null;

        var member = metadata.GetMemberReference((MemberReferenceHandle)handle);
        if (member.GetKind() != MemberReferenceKind.Method)
            return null;
        var (owner, type) = MemberOwner(metadata, assembly, member.Parent);
        var name = metadata.GetString(member.Name);
        var keyForMember = new MethodKey(owner, type, name, FormatSignature(member.DecodeMethodSignature(SignatureNames.Unscoped, null)));
        string? closedType = member.Parent.Kind == HandleKind.TypeSpecification && type.StartsWith("Verse.DefDatabase", StringComparison.Ordinal)
            ? metadata.GetTypeSpecification((TypeSpecificationHandle)member.Parent).DecodeSignature(SignatureNames.Unscoped, null)
            : null;
        return new Call(type, name, keyForMember, closedType);
    }

    private static MethodKey DefinitionKey(MetadataReader metadata, string assembly, MethodDefinition method) =>
        new(assembly, TypeName(metadata, method.GetDeclaringType()), metadata.GetString(method.Name),
            FormatSignature(method.DecodeSignature(SignatureNames.Unscoped, null)));

    // Compare the overloads referenced in compiled IL, including generic arity and optional parameters.
    public static IReadOnlyList<string> MissingApiMethods(string consumer, string provider, string assembly, string type)
    {
        using var source = File.OpenRead(consumer);
        using var sourcePe = new PEReader(source);
        var sourceMd = sourcePe.GetMetadataReader();
        using var runtime = File.OpenRead(provider);
        using var runtimePe = new PEReader(runtime);
        var runtimeMd = runtimePe.GetMetadataReader();
        var available = runtimeMd.TypeDefinitions.Where(handle => TypeName(runtimeMd, handle) == type)
            .SelectMany(handle => runtimeMd.GetTypeDefinition(handle).GetMethods())
            .Select(handle => DefinitionKey(runtimeMd, assembly, runtimeMd.GetMethodDefinition(handle))).ToHashSet();
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var handle in sourceMd.MemberReferences)
        {
            var member = sourceMd.GetMemberReference(handle);
            if (member.GetKind() != MemberReferenceKind.Method || member.Parent.Kind != HandleKind.TypeReference ||
                MemberOwner(sourceMd, "", member.Parent) != (assembly, type))
                continue;
            var name = sourceMd.GetString(member.Name);
            var signature = FormatSignature(member.DecodeMethodSignature(SignatureNames.Unscoped, null));
            if (!available.Contains(new MethodKey(assembly, type, name, signature)))
                missing.Add($"{type}.{name} {signature}");
        }
        return missing.ToList();
    }

    public static string[] MissingSaveConstructors(string path, string baseType, string argument)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata)
            return Array.Empty<string>();
        var metadata = pe.GetMetadataReader();
        return metadata.TypeDefinitions.Where(handle =>
        {
            var type = metadata.GetTypeDefinition(handle);
            return (type.Attributes & TypeAttributes.Abstract) == 0 && IsSaveType(type.BaseType) &&
                !type.GetMethods().Select(metadata.GetMethodDefinition).Any(method =>
                    metadata.GetString(method.Name) == ".ctor" &&
                    (method.Attributes & MethodAttributes.MemberAccessMask) == MethodAttributes.Public &&
                    method.DecodeSignature(SignatureNames.Unscoped, null).ParameterTypes.SequenceEqual(new[] { argument }));
        }).Select(handle => TypeName(metadata, handle)).OrderBy(name => name, StringComparer.Ordinal).ToArray();

        bool IsSaveType(EntityHandle parent)
        {
            while (!parent.IsNil)
            {
                if (TypeName(metadata, parent) == baseType)
                    return true;
                if (parent.Kind != HandleKind.TypeDefinition)
                    break;
                parent = metadata.GetTypeDefinition((TypeDefinitionHandle)parent).BaseType;
            }
            return false;
        }
    }

    internal static bool HasMethod(string path, string typeName, string name, string returnType, params string[] parameters) =>
        HasMethodWithImplFlags(path, typeName, name, returnType, 0, parameters);

    public static bool HasMethodWithImplFlags(string path, string typeName, string name, string returnType,
        MethodImplAttributes required, params string[] parameters)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata)
            return false;
        var metadata = pe.GetMetadataReader();
        foreach (var handle in metadata.TypeDefinitions)
        {
            if (TypeName(metadata, handle) != typeName)
                continue;
            foreach (var methodHandle in metadata.GetTypeDefinition(handle).GetMethods())
            {
                var method = metadata.GetMethodDefinition(methodHandle);
                if (metadata.GetString(method.Name) != name || (method.ImplAttributes & required) != required)
                    continue;
                var signature = method.DecodeSignature(SignatureNames.Unscoped, null);
                if (signature.ReturnType == returnType && signature.ParameterTypes.SequenceEqual(parameters))
                    return true;
            }
        }
        return false;
    }

    private static string FormatSignature(MethodSignature<string> signature) =>
        $"{signature.Header.RawValue}:{signature.GenericParameterCount}:{signature.ReturnType}({string.Join(",", signature.ParameterTypes)})";

    private static (string Assembly, string Type) MemberOwner(MetadataReader metadata, string assembly, EntityHandle handle)
    {
        if (handle.Kind == HandleKind.TypeSpecification)
        {
            var name = metadata.GetTypeSpecification((TypeSpecificationHandle)handle).DecodeSignature(SignatureNames.Scoped, null);
            int scope = name.IndexOf('!');
            int generic = name.IndexOf('<');
            if (generic >= 0)
                name = name[..generic];
            return scope >= 0 && scope < name.Length ? (name[..scope], name[(scope + 1)..]) : ("", name);
        }

        var scopeHandle = handle;
        while (scopeHandle.Kind == HandleKind.TypeReference)
            scopeHandle = metadata.GetTypeReference((TypeReferenceHandle)scopeHandle).ResolutionScope;
        string owner = scopeHandle.Kind == HandleKind.AssemblyReference
            ? metadata.GetString(metadata.GetAssemblyReference((AssemblyReferenceHandle)scopeHandle).Name)
            : assembly;
        return (owner, TypeName(metadata, handle));
    }

    private sealed class SignatureNames : ISignatureTypeProvider<string, object?>
    {
        public static readonly SignatureNames Scoped = new(true);
        public static readonly SignatureNames Unscoped = new(false);

        private readonly bool includeAssembly;

        private SignatureNames(bool includeAssembly) => this.includeAssembly = includeAssembly;

        public string GetArrayType(string elementType, ArrayShape shape) => $"{elementType}[{shape.Rank}]";
        public string GetByReferenceType(string elementType) => elementType + "&";
        public string GetFunctionPointerType(MethodSignature<string> signature) => "fnptr " + FormatSignature(signature);
        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) => $"{genericType}<{string.Join(",", typeArguments)}>";
        public string GetGenericMethodParameter(object? genericContext, int index) => "!!" + index;
        public string GetGenericTypeParameter(object? genericContext, int index) => "!" + index;
        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => $"{unmodifiedType} mod({isRequired},{modifier})";
        public string GetPinnedType(string elementType) => elementType + " pinned";
        public string GetPointerType(string elementType) => elementType + "*";
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();
        public string GetSZArrayType(string elementType) => elementType + "[]";
        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) =>
            includeAssembly ? $"{reader.GetString(reader.GetAssemblyDefinition().Name)}!{TypeName(reader, handle)}" : TypeName(reader, handle);
        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        {
            if (!includeAssembly)
                return TypeName(reader, handle);
            var (assembly, type) = MemberOwner(reader, reader.GetString(reader.GetAssemblyDefinition().Name), handle);
            return $"{assembly}!{type}";
        }
        public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) =>
            reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);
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
