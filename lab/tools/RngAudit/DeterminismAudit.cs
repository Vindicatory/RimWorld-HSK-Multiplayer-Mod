using System.Reflection.Emit;
using System.Reflection.Metadata.Ecma335;

namespace HskLab.RngAudit;

public sealed record DeterminismFinding(string Category, string Status, string PackageId, string AssemblyPath,
    string Method, int MethodToken, int IlOffset, string Evidence);

public static partial class AssemblyAudit
{
    private const string Review = "Review";
    private const string Registered = "Registration evidence";
    private const string SyncAttribute = "Multiplayer.API.SyncMethodAttribute";

    public static IReadOnlyList<DeterminismFinding> ScanDeterminism(string path) =>
        FindDeterminism(ReadAssembly(new AssemblyInput(path, ""), null, collectDetails: true));

    private static IReadOnlyList<DeterminismFinding> FindDeterminism(Method[] methods, string? runPath = null)
    {
        var roots = methods.Where(method => method.Details != null).ToArray();
        var findings = new List<DeterminismFinding>();
        foreach (var method in roots)
        {
            FindLocalCaches(method, findings);
            FindCheckpointDictionaryRisks(method, findings);
            FindUnusedAllocations(method, findings);
        }

        FindReplayContracts(methods, roots, findings, runPath);
        FindUnsavedDetonationTimers(roots, findings);
        FindDrawingScratchReads(roots, findings);
        FindVisualMutations(roots, findings);
        FindCommands(methods, roots, findings);
        FindPawnGeneration(methods, findings);
        FindJobInputRisks(methods, roots, findings);
        return findings.OrderBy(finding => finding.Category, StringComparer.Ordinal)
            .ThenBy(finding => finding.Status == Registered)
            .ThenBy(finding => finding.PackageId, StringComparer.Ordinal)
            .ThenBy(finding => finding.Method, StringComparer.Ordinal)
            .ThenBy(finding => finding.IlOffset).ToArray();
    }

    private static DeterminismFinding Finding(string category, Method method, int offset, string evidence, string status = Review) =>
        new(category, status, method.Input.PackageId, method.Input.Path, method.FullName, MetadataTokens.GetToken(method.Handle), offset, evidence);

    private static void FindLocalCaches(Method method, List<DeterminismFinding> findings)
    {
        var instructions = method.Details!.Instructions;
        if (!instructions.Any(instruction => instruction.Code.FlowControl == FlowControl.Cond_Branch))
            return;

        bool lookup = instructions.Any(instruction => instruction.IsCall && instruction.Symbol is Call call &&
            call.Name is "TryGetValue" or "GetOrAdd" or "GetValue" or "get_Item" or "ContainsKey" or "SetOrRefresh" or "TryGetCachedValue");
        var reported = new HashSet<FieldUse>();
        for (int i = 0; i < instructions.Count; i++)
        {
            var instruction = instructions[i];
            if (instruction.Symbol is not FieldUse field || !IsFieldRead(instruction.Code))
                continue;
            bool namedCache = HasCacheName(field.Name) || HasCacheName(field.FieldType);
            bool staticField = instruction.Code == OpCodes.Ldsfld || instruction.Code == OpCodes.Ldsflda;
            bool staticLookup = staticField && field.FieldType.Contains("Dictionary", StringComparison.Ordinal)
                && (method.Key.Name.EndsWith("Prefix", StringComparison.Ordinal) || method.Key.Name.Contains("Tick", StringComparison.Ordinal));
            bool directBranch = i + 1 < instructions.Count && instructions[i + 1].Code.FlowControl == FlowControl.Cond_Branch;
            if ((namedCache || staticLookup) && (lookup || directBranch) && reported.Add(field))
            {
                string storage = staticField ? "static" : "instance";
                findings.Add(Finding("Local cache", method, instruction.Offset,
                    $"{storage} field {field.FullName} ({field.FieldType}) read on a path with a cache lookup or branch"));
            }
        }
    }

    private static void FindDrawingScratchReads(Method[] methods, List<DeterminismFinding> findings)
    {
        static bool Draws(Method method) => IsUiEntry(method) || method.Key.Name.StartsWith("Draw", StringComparison.Ordinal);

        static IEnumerable<(FieldUse Field, int Offset, bool Clears)> Reads(Method method)
        {
            var body = method.Details!.Instructions;
            for (int i = 0; i < body.Count; i++)
                if (body[i].Code == OpCodes.Ldsfld && body[i].Symbol is FieldUse field &&
                    field.FieldType.Contains("System.Collections.Generic.List", StringComparison.Ordinal))
                    yield return (field, body[i].Offset, i + 1 < body.Count && body[i + 1].IsCall &&
                        body[i + 1].Symbol is Call { Name: "Clear" });
        }

        var writers = new Dictionary<FieldUse, Method>();
        foreach (var drawing in methods.Where(Draws))
            foreach (var access in Reads(drawing).Where(access => access.Clears))
                writers.TryAdd(access.Field, drawing);
        if (writers.Count == 0) return;

        foreach (var reader in methods.Where(method => !Draws(method) &&
            method.Details!.Instructions.Any(instruction => instruction.Code.FlowControl == FlowControl.Cond_Branch)))
        {
            var accesses = Reads(reader).GroupBy(access => access.Field);
            foreach (var group in accesses)
                if (writers.TryGetValue(group.Key, out var writer) && group.All(access => !access.Clears))
                    findings.Add(Finding("Drawing scratch state", reader, group.First().Offset,
                        $"reads static list {group.Key.FullName} rebuilt by {writer.FullName}; replay can see a different list"));
        }
    }

    private static void FindCheckpointDictionaryRisks(Method method, List<DeterminismFinding> findings)
    {
        if (method.Key.Name != "ExposeData") return;
        var body = method.Details!.Instructions;
        for (int i = 0; i + 3 < body.Count; i++)
        {
            if ((body[i].Code != OpCodes.Ldflda && body[i].Code != OpCodes.Ldsflda) || body[i].Symbol is not FieldUse field ||
                !field.FieldType.Contains("Dictionary", StringComparison.Ordinal) ||
                body[i + 1].Code != OpCodes.Ldstr)
                continue;
            // The first call after the dictionary, label, modes and working lists consumes the arguments.
            var call = body.Skip(i + 4).Take(12).FirstOrDefault(op => op.IsCall);
            if (call.Symbol is not Call { Type: "Verse.Scribe_Collections", Name: "Look" }) continue;
            if (field.FieldType.EndsWith(",Verse.AI.Group.LordToil>", StringComparison.Ordinal) && body[i + 3].Code == OpCodes.Ldc_I4_1)
                findings.Add(Finding("Checkpoint serialization", method, body[i].Offset,
                    $"{field.FullName} saves a LordToil graph node with LookMode.Value"));
            if (body[i].Code == OpCodes.Ldsflda && field.FieldType.Contains("<Verse.Pawn,", StringComparison.Ordinal) &&
                body[i + 2].Code == OpCodes.Ldc_I4_3 && body[i + 3].Code == OpCodes.Ldc_I4_2)
                findings.Add(Finding("Checkpoint serialization", method, body[i].Offset,
                    $"{field.FullName} saves a static index with pawn reference keys and deep values; verify ownership in the snapshot"));
        }
    }

    private static bool HasCacheName(string name) =>
        name.Contains("cache", StringComparison.OrdinalIgnoreCase) || name.Contains("memoiz", StringComparison.OrdinalIgnoreCase);

    private static void FindUnsavedDetonationTimers(Method[] roots, List<DeterminismFinding> findings)
    {
        var byType = roots.ToLookup(method => (method.Input.Path, method.Key.Type));
        foreach (var tick in roots.Where(method => method.Key.Name is "Tick" or "TickRare" or "TickLong" &&
            method.Calls.Any(call => call.Name is "Explode" or "Detonate")))
        {
            var saved = byType[(tick.Input.Path, tick.Key.Type)]
                .Where(method => method.Key.Name is "ExposeData" or "PostExposeData")
                .SelectMany(method => method.Details!.Instructions)
                .Where(instruction => instruction.Code == OpCodes.Ldflda).Select(instruction => instruction.Symbol).ToHashSet();
            foreach (var write in tick.Details!.Instructions.Where(instruction => instruction.Code == OpCodes.Stfld))
                if (write.Symbol is FieldUse field && field.Type == tick.Key.Type &&
                    field.Name.StartsWith("ticksTo", StringComparison.OrdinalIgnoreCase) && !saved.Contains(field))
                    findings.Add(Finding("Unsaved detonation timer", tick, write.Offset,
                        $"{field.FullName} changes on a detonation path and is absent from the type's save method"));
        }
    }

    private static bool IsFieldRead(OpCode code) =>
        code == OpCodes.Ldfld || code == OpCodes.Ldflda || code == OpCodes.Ldsfld || code == OpCodes.Ldsflda;

    private static void FindUnusedAllocations(Method method, List<DeterminismFinding> findings)
    {
        var details = method.Details!;
        var body = details.Instructions;
        Dictionary<int, int>? byOffset = null;
        for (int i = 0; i < body.Count; i++)
        {
            if (!body[i].IsCall || body[i].Symbol is not Call call)
                continue;
            int next = i + 1;
            while (next < body.Count && body[next].Code == OpCodes.Nop)
                next++;
            if (next == body.Count)
                continue;
            var use = body[next];
            if (call.Name == "NonScanJob" && call.Type.StartsWith("RimWorld.WorkGiver", StringComparison.Ordinal) &&
                (use.Code == OpCodes.Brfalse || use.Code == OpCodes.Brfalse_S || use.Code == OpCodes.Brtrue || use.Code == OpCodes.Brtrue_S ||
                    (use.Code == OpCodes.Ldnull && next + 1 < body.Count && (body[next + 1].Code == OpCodes.Ceq || body[next + 1].Code == OpCodes.Cgt_Un))))
                findings.Add(Finding("Shared ID", method, body[i].Offset,
                    $"{call} is used only as a null check at IL_{use.Offset:X4}; the speculative job can consume a shared ID"));

            if (!AllocatesId(call))
                continue;
            if (use.Code == OpCodes.Pop)
            {
                findings.Add(Finding("Shared ID", method, body[i].Offset, $"{call} result discarded at IL_{use.Offset:X4}"));
                continue;
            }
            if (details.HasExceptionHandlers || StoreLocal(use) is not { } local)
                continue;

            byOffset ??= body.Select((instruction, index) => (instruction.Offset, index)).ToDictionary(item => item.Offset, item => item.index);
            if (FindUnusedReturn(body, byOffset, next + 1, local) is { } exit)
                findings.Add(Finding("Shared ID", method, body[i].Offset,
                    $"{call} stores local {local}; {exit.Reason} at IL_{exit.Offset:X4} can discard it before its first read"));
        }
    }

    private static bool AllocatesId(Call call) =>
        (call.Type == "Verse.JobMaker" && call.Name == "MakeJob")
        || (call.Type == "Verse.ThingMaker" && call.Name == "MakeThing")
        || (call.Type == "RimWorld.UniqueIDsManager" && call.Name.StartsWith("GetNext", StringComparison.Ordinal));

    private static (int Offset, string Reason)? FindUnusedReturn(IReadOnlyList<Instruction> body, Dictionary<int, int> byOffset, int start, int local)
    {
        var seen = new HashSet<int>();
        var pending = new Stack<int>();
        pending.Push(start);
        while (pending.TryPop(out int index) && index < body.Count)
        {
            if (!seen.Add(index))
                continue;
            var instruction = body[index];
            if (ReadLocal(instruction) == local)
                continue;
            if (instruction.Code == OpCodes.Ret)
                return (instruction.Offset, "a normal exit");
            var flow = instruction.Code.FlowControl;
            if (flow is FlowControl.Return or FlowControl.Throw || instruction.Code == OpCodes.Jmp)
                continue;

            // An overwrite also discards this allocation; later reads then use another value.
            if (StoreLocal(instruction) == local)
                return (instruction.Offset, "an overwrite");
            if (flow != FlowControl.Branch)
                pending.Push(index + 1);
            if (flow is not (FlowControl.Branch or FlowControl.Cond_Branch))
                continue;
            if (instruction.Symbol is int[] targets)
            {
                foreach (int target in targets)
                    if (byOffset.TryGetValue(target, out int destination))
                        pending.Push(destination);
            }
            else if (byOffset.TryGetValue(instruction.Value, out int destination))
            {
                pending.Push(destination);
            }
        }
        return null;
    }

    private static int? StoreLocal(Instruction instruction)
    {
        var code = instruction.Code;
        if (code == OpCodes.Stloc || code == OpCodes.Stloc_S) return instruction.Value;
        if (code == OpCodes.Stloc_0) return 0;
        if (code == OpCodes.Stloc_1) return 1;
        if (code == OpCodes.Stloc_2) return 2;
        if (code == OpCodes.Stloc_3) return 3;
        return null;
    }

    private static int? ReadLocal(Instruction instruction)
    {
        var code = instruction.Code;
        if (code == OpCodes.Ldloc || code == OpCodes.Ldloc_S || code == OpCodes.Ldloca || code == OpCodes.Ldloca_S)
            return instruction.Value;
        if (code == OpCodes.Ldloc_0) return 0;
        if (code == OpCodes.Ldloc_1) return 1;
        if (code == OpCodes.Ldloc_2) return 2;
        if (code == OpCodes.Ldloc_3) return 3;
        return null;
    }

    private static void FindCommands(Method[] methods, Method[] roots, List<DeterminismFinding> findings)
    {
        var byKey = methods.ToLookup(method => method.Key);
        var named = methods.ToLookup(method => (method.Key.Type, method.Key.Name));
        var types = methods.ToLookup(method => method.Key.Type, StringComparer.Ordinal);
        var registrations = FindRegistrations(roots, byKey, named, types);
        var savedFields = FindSavedFields(roots);
        var candidates = new Dictionary<Method, (int Offset, string Evidence)>();
        foreach (var method in roots)
        {
            var details = method.Details!;
            var attribute = details.Attributes.FirstOrDefault(IsSyncAttribute);
            if (attribute != null)
                candidates.TryAdd(method, (0, attribute == SyncAttribute ? $"multiplayer attribute {attribute}" : $"mod-specific sync attribute {attribute}"));

            if (details.OverridesVirtualMethod && IsGameMutation(method.Key.Type, method.Key.Name, types))
                candidates.TryAdd(method, (0, $"gameplay command override {method.FullName}"));
        }

        foreach (var root in roots.Where(IsUiEntry))
        {
            foreach (var instruction in root.Details!.Instructions)
            {
                if (!instruction.IsMethodPointer || instruction.Symbol is not Call call)
                    continue;
                var callback = ResolveTarget(byKey, root, call);
                if (callback?.Details != null && !candidates.ContainsKey(callback)
                    && FindGameplayWrite(callback, byKey, types, registrations, savedFields) is { } command)
                {
                    candidates.Add(callback, (command.Offset, $"UI callback from {root.FullName}; {command.Evidence}"));
                }
            }

            if (root.Key.Name is "ProcessInput" or "DoWindowContents" or "GizmoOnGUI" &&
                !candidates.ContainsKey(root) && FindGameplayWrite(root, byKey, types, registrations, savedFields) is { } write)
                candidates.Add(root, (write.Offset, $"UI entry {root.FullName}; {write.Evidence}"));
        }

        foreach (var (method, candidate) in candidates)
        {
            bool registered = registrations.TryGetValue(method, out string? evidence);
            findings.Add(Finding("Command sync", method, candidate.Offset,
                registered ? $"{candidate.Evidence}; {evidence}" : $"{candidate.Evidence}; no resolved Multiplayer registration",
                registered ? Registered : Review));
        }
    }

    private static bool IsSyncAttribute(string value) => value == "DubsMintMenus.MP"
        || value.EndsWith(".SyncMethodAttribute", StringComparison.Ordinal)
        || value.EndsWith("+SyncMethodAttribute", StringComparison.Ordinal)
        || value.EndsWith(".SyncMethod", StringComparison.Ordinal) || value.EndsWith("+SyncMethod", StringComparison.Ordinal);

    private static bool IsUiEntry(Method method)
    {
        var name = method.Key.Name;
        return name is "GetGizmos" or "CompGetGizmosExtra" or "GetFloatMenuOptions" or "DoWindowContents" or "ProcessInput" or "GizmoOnGUI"
            || (method.BaseType == "Verse.Window" && name.StartsWith("Draw", StringComparison.Ordinal))
            || (name == "MoveNext" && (method.Key.Type.Contains("<GetGizmos>", StringComparison.Ordinal)
                || method.Key.Type.Contains("<CompGetGizmosExtra>", StringComparison.Ordinal)
                || method.Key.Type.Contains("<GetFloatMenuOptions>", StringComparison.Ordinal)));
    }

    private static (int Offset, string Evidence)? FindGameplayWrite(Method root, ILookup<MethodKey, Method> byKey,
        ILookup<string, Method> types, Dictionary<Method, string> registrations, HashSet<FieldUse> savedFields)
    {
        var seen = new HashSet<Method> { root };
        var pending = new Queue<(Method Method, int Depth, int? EntryOffset)>();
        pending.Enqueue((root, 0, null));
        while (pending.TryDequeue(out var item) && seen.Count <= 256)
        {
            var method = item.Method;
            var instructions = method.Details!.Instructions;
            for (int i = 0; i < instructions.Count; i++)
            {
                var instruction = instructions[i];
                if (instruction.Code == OpCodes.Stfld && instruction.Symbol is FieldUse field)
                {
                    if (savedFields.Contains(field))
                        return (item.EntryOffset ?? instruction.Offset, $"{method.FullName} at IL_{instruction.Offset:X4} writes saved field {field.FullName}");
                    if (IsGameType(field.Type, types))
                        return (item.EntryOffset ?? instruction.Offset, $"{method.FullName} at IL_{instruction.Offset:X4} writes {field.FullName}");
                }
                if (!instruction.IsCall || instruction.Symbol is not Call call)
                    continue;
                var target = ResolveTarget(byKey, method, call);
                if (target != null && registrations.ContainsKey(target))
                    continue;
                if (i > 0 && call.Name == "Clear" && call.Type.StartsWith("System.Collections.Generic.", StringComparison.Ordinal)
                    && ReadSavedCollection(method, instructions[i - 1], byKey, savedFields) is { } collection)
                    return (item.EntryOffset ?? instruction.Offset, $"{method.FullName} at IL_{instruction.Offset:X4} clears saved collection {collection.FullName}");
                if (IsGameMutation(call.Type, call.Name, types))
                    return (item.EntryOffset ?? instruction.Offset, $"{method.FullName} at IL_{instruction.Offset:X4} calls {call}");
                if (item.Depth < 4 && target?.Details != null && seen.Add(target))
                    pending.Enqueue((target, item.Depth + 1, item.EntryOffset ?? instruction.Offset));
            }
        }
        return null;
    }

    private static HashSet<FieldUse> FindSavedFields(IEnumerable<Method> methods)
    {
        var saved = new HashSet<FieldUse>();
        foreach (var method in methods.Where(method => method.Key.Name is "ExposeData" or "PostExposeData"))
        {
            var instructions = method.Details!.Instructions;
            for (int i = 0; i < instructions.Count; i++)
            {
                if (!instructions[i].IsCall || instructions[i].Symbol is not Call { Name: "Look" } call
                    || !call.Type.StartsWith("Verse.Scribe_", StringComparison.Ordinal))
                    continue;
                for (int j = i - 1; j >= Math.Max(0, i - 16); j--)
                {
                    var previous = instructions[j];
                    if (previous.IsCall && previous.Symbol is Call { Type: "System.Array", Name: "Empty" })
                        continue;
                    if (previous.IsCall || previous.Code.FlowControl is FlowControl.Branch or FlowControl.Cond_Branch)
                        break;
                    if (previous.Code == OpCodes.Ldflda && previous.Symbol is FieldUse field)
                        saved.Add(field);
                }
            }
        }
        return saved;
    }

    private static FieldUse? ReadSavedCollection(Method caller, Instruction receiver, ILookup<MethodKey, Method> byKey,
        HashSet<FieldUse> savedFields)
    {
        if (receiver.Code == OpCodes.Ldfld && receiver.Symbol is FieldUse field)
            return savedFields.Contains(field) ? field : null;
        if (!receiver.IsCall || receiver.Symbol is not Call call || !call.Name.StartsWith("get_", StringComparison.Ordinal))
            return null;
        var getter = ResolveTarget(byKey, caller, call)?.Details?.Instructions;
        if (getter is { Count: 3 } && getter[0].Code == OpCodes.Ldarg_0 && getter[1].Code == OpCodes.Ldfld
            && getter[1].Symbol is FieldUse property && getter[2].Code == OpCodes.Ret && savedFields.Contains(property))
            return property;
        return null;
    }

    private static bool IsGameMutation(string type, string name, ILookup<string, Method> types) =>
        ((name is "OrderAttack" or "SetForcedTarget" or "Kill" or "Destroy" or "DeSpawn" or "SetFaction"
            or "TryTakeOrderedJob" or "TryTakeOrderedJobPrioritizedWork" or "StartJob" or "EndCurrentJob" or "SetForbidden"
            or "set_Forbidden" or "set_Drafted" or "EnqueueFirst" or "EnqueueLast")
            && IsGameType(type, types))
        || (type == "Verse.GenSpawn" && name == "Spawn")
        || (type == "Verse.ForbidUtility" && name == "SetForbidden")
        || (type is "Verse.DesignationManager" or "RimWorld.DesignationManager" && name is "AddDesignation" or "RemoveDesignation");

    private static bool IsGameType(string type, ILookup<string, Method> types)
    {
        for (int level = 0; level < 16; level++)
        {
            if (type is "Verse.Thing" or "Verse.Pawn" or "Verse.Building" or "Verse.Map" or "Verse.ThingComp"
                or "Verse.AI.Job" or "Verse.AI.JobQueue" or "Verse.AI.Pawn_JobTracker" or "RimWorld.Building_Turret"
                or "RimWorld.Pawn_DraftController" or "RimWorld.Planet.WorldObject")
                return true;
            var parent = types[type].FirstOrDefault()?.BaseType;
            if (parent == null || parent == type)
                return false;
            type = parent;
        }
        return false;
    }
}
