using System.Reflection.Emit;

namespace HskLab.RngAudit;

public static partial class AssemblyAudit
{
    private static Dictionary<Method, string> FindRegistrations(Method[] roots, ILookup<MethodKey, Method> byKey,
        ILookup<(string Type, string Name), Method> named, ILookup<string, Method> types)
    {
        var registrations = new Dictionary<Method, string>();
        var attributeRegistrars = new Dictionary<AssemblyInput, string>();
        var wrappers = new Dictionary<Method, bool>();
        foreach (var root in roots)
        {
            var instructions = root.Details!.Instructions;
            var typeHints = instructions.Select(TypeHint).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
            for (int i = 0, lastRegistration = -1; i < instructions.Count; i++)
            {
                var instruction = instructions[i];
                if (!instruction.IsCall || instruction.Symbol is not Call call || !call.Name.Contains("Register", StringComparison.Ordinal))
                    continue;

                bool registerAll = IsAttributeRegistrar(call);
                bool direct = IsMethodRegistrar(call);
                if (!registerAll && !direct && !CallsMethodRegistrar(root, call))
                    continue;

                // A separate literal or method token is required for each registration call.
                int start = Math.Max(lastRegistration + 1, i - 24);
                var arguments = instructions.Skip(start).Take(i - start).ToArray();
                lastRegistration = i;
                string evidence = $"registration path from {root.FullName} at IL_{instruction.Offset:X4}";
                if (registerAll)
                {
                    if (arguments.Any(argument => argument.IsCall && argument.Symbol is Call
                            { Type: "System.Reflection.Assembly", Name: "GetExecutingAssembly" })
                        || arguments.Select(TypeHint).OfType<string>().Any(type => types[type].Any(method => method.Input == root.Input)))
                        attributeRegistrars.TryAdd(root.Input, evidence);
                    continue;
                }

                var methodTokens = arguments.Where(argument => argument.Code == OpCodes.Ldtoken && argument.Symbol is Call).ToArray();
                if (methodTokens.Length == 1 && methodTokens[0].Symbol is Call methodToken
                    && ResolveTarget(byKey, root, methodToken) is { } referenced)
                {
                    registrations.TryAdd(referenced, evidence);
                    continue;
                }

                var names = arguments.Where(argument => argument.Code == OpCodes.Ldstr).Select(argument => (string)argument.Symbol!)
                    .Where(name => !types.Contains(name)).Distinct(StringComparer.Ordinal).ToArray();
                var nearbyTypes = arguments.Select(TypeHint).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
                Method[] targets = MatchingMethods(nearbyTypes, names);
                if (targets.Length == 0)
                    targets = MatchingMethods(typeHints, names);
                if (targets.Length == 1)
                    registrations.TryAdd(targets[0], evidence);
            }
        }

        foreach (var method in roots)
            if (method.Details!.Attributes.Contains(SyncAttribute) && attributeRegistrars.TryGetValue(method.Input, out string? evidence))
                registrations.TryAdd(method, $"{SyncAttribute} with {evidence}");

        return registrations;

        string? TypeHint(Instruction instruction) => instruction.Symbol is string text && types.Contains(text) ? text : null;

        Method[] MatchingMethods(IEnumerable<string> candidates, IEnumerable<string> names) =>
            (from type in candidates
             from name in names
             from method in named[(type, name)]
             select method).Distinct().Take(2).ToArray();

        bool CallsMethodRegistrar(Method caller, Call call)
        {
            var wrapper = ResolveTarget(byKey, caller, call);
            if (wrapper?.Details == null)
                return false;
            if (!wrappers.TryGetValue(wrapper, out bool found))
                wrappers[wrapper] = found = wrapper.Details.Instructions.Any(instruction => instruction.IsCall &&
                    instruction.Symbol is Call nested && IsMethodRegistrar(nested));
            return found;
        }
    }

    private static bool IsMethodRegistrar(Call call) =>
        (call.Type is "Multiplayer.API.MP" or "Multiplayer.Client.Sync" && call.Name == "RegisterSyncMethod")
        || (call.Type == "Multiplayer.Client.SyncMethod" && call.Name == "Register");

    private static bool IsAttributeRegistrar(Call call) =>
        (call.Type == "Multiplayer.API.MP" && call.Name == "RegisterAll")
        || (call.Type == "Multiplayer.Client.Sync" && call.Name == "RegisterAllAttributes");
}
