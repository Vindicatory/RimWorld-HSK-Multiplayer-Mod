using System.Reflection.Emit;

namespace HskLab.RngAudit;

public static partial class AssemblyAudit
{
    private static void FindJobInputRisks(Method[] methods, Method[] roots, List<DeterminismFinding> findings)
    {
        var byKey = methods.ToLookup(method => method.Key);
        foreach (var root in roots)
        {
            FindLocalSimulationReads(root, findings);

            if (root.Details!.Instructions.FirstOrDefault(instruction => instruction.IsCall &&
                instruction.Symbol is Call call && IsJobCreation(call)) is { Symbol: Call creation } allocation)
            {
                var seen = new HashSet<FieldUse>();
                var helpers = root.Calls.Select(call => ResolveTarget(byKey, root, call)).OfType<Method>()
                    .Where(method => method.Details != null).Distinct();
                foreach (var method in helpers.Prepend(root))
                {
                    foreach (var read in method.Details!.Instructions.Where(instruction => IsFieldRead(instruction.Code)))
                    {
                        if (read.Symbol is not FieldUse field || !IsLocalJobInput(field) || !seen.Add(field))
                            continue;
                        findings.Add(Finding("Job decision input", root, allocation.Offset,
                            $"{creation} is reachable from a method reading {field.FullName} at {method.FullName} IL_{read.Offset:X4}"));
                    }
                }
            }

            if (root.Key.Name is "JobOnCell" or "JobOnThing" &&
                FindPawnCall(root, byKey, IsJobEligibilityRandom) is { } rng)
            {
                findings.Add(Finding("Work eligibility RNG", root, 0,
                    $"the work scanner may call this method as an eligibility probe; RNG path {rng}"));
            }

            if (root.Key.Name == "Available" && FindPawnCall(root, byKey, IsJobCreation) is { } job)
                findings.Add(Finding("Availability job allocation", root, 0,
                    $"an availability query can allocate a job through {job}"));

            if (root.Key.Name is "PotentialWorkThingsGlobal" or "ShouldSkip" &&
                FindPawnCall(root, byKey, call => call is
                    { Type: "RimWorld.ListerHaulables", Name: "ThingsPotentiallyNeedingHauling" }) is { } haulables)
                findings.Add(Finding("Hauling candidate cache", root, 0,
                    $"work selection reads the incrementally refreshed haulables cache through {haulables}"));
        }

        FindSharedJobContext(roots, findings);
    }

    private static bool IsJobEligibilityRandom(Call call) =>
        IsRandom(call) || call is { Type: "RimWorld.Pawn_MeleeVerbs", Name: "TryGetMeleeVerb" };

    private static void FindLocalSimulationReads(Method method, List<DeterminismFinding> findings)
    {
        var signature = method.Key.Signature;
        if (!signature.Contains("Verse.Pawn", StringComparison.Ordinal) &&
            !signature.Contains("Verse.AI.Pawn_JobTracker", StringComparison.Ordinal) &&
            !signature.Contains("Verse.AI.Job", StringComparison.Ordinal))
            return;
        foreach (var instruction in method.Details!.Instructions)
        {
            string? source = instruction switch
            {
                { IsCall: true, Symbol: Call { Type: "Verse.RealTime", Name: "get_frameCount" } call } => call.ToString(),
                { IsCall: true, Symbol: Call { Type: "UnityEngine.Time", Name: "get_frameCount" } call } => call.ToString(),
                { IsCall: true, Symbol: Call { Type: "Verse.TickManager", Name: "get_CurTimeSpeed" } call } => call.ToString(),
                { Symbol: FieldUse { Type: "Verse.RealTime", Name: "frameCount" } field } when IsFieldRead(instruction.Code) => field.FullName,
                _ => null,
            };
            if (source != null)
                findings.Add(Finding("Local simulation input", method, instruction.Offset,
                    $"pawn or job path reads {source}; verify that it cannot change job selection or RNG use"));
        }
    }

    private static void FindSharedJobContext(Method[] roots, List<DeterminismFinding> findings)
    {
        var byAssembly = roots.ToLookup(method => method.Input.Path, StringComparer.OrdinalIgnoreCase);
        var transpilerTypes = roots.Where(method => method.Key.Name == "Transpiler")
            .Select(method => (method.Input.Path, method.Key.Type)).ToHashSet();
        foreach (var reader in roots.Where(method => method.FullName.Contains("Job", StringComparison.Ordinal) ||
            method.FullName.Contains("Forbid", StringComparison.Ordinal) || method.FullName.Contains("Toil", StringComparison.Ordinal) ||
            method.FullName.Contains("Stance", StringComparison.Ordinal)))
        {
            var seen = new HashSet<FieldUse>();
            foreach (var instruction in reader.Details!.Instructions)
            {
                if (instruction.Code != OpCodes.Ldsfld || instruction.Symbol is not FieldUse field ||
                    !IsJobContextField(field) || !seen.Add(field))
                    continue;

                var writers = byAssembly[reader.Input.Path].Where(candidate => (candidate != reader || field.Name == "used") &&
                    (candidate.Details!.Instructions.Any(write => write.Code == OpCodes.Stsfld && Equals(write.Symbol, field)) ||
                    (candidate.Key.Name is "Transpiler" or ".cctor" &&
                        transpilerTypes.Contains((candidate.Input.Path, candidate.Key.Type)) &&
                        candidate.Details.Instructions.Any(value => value.Code == OpCodes.Ldstr && Equals(value.Symbol, field.Name)))))
                    .Select(candidate => candidate.FullName).Distinct(StringComparer.Ordinal).Take(4).ToArray();
                if (writers.Length != 0)
                    findings.Add(Finding("Shared job context", reader, instruction.Offset,
                        $"reads static {field.FullName}; writer or patch binding: {string.Join(", ", writers)}; verify the value belongs to the simulated actor or is restored at scope exit"));
            }
        }
    }

    private static bool IsJobContextField(FieldUse field) =>
        field.FieldType == "Verse.Pawn" ||
        (field.FieldType == "Boolean" && (field.Name == "used" || field.Name.StartsWith("check", StringComparison.OrdinalIgnoreCase)));

    private static bool IsLocalJobInput(FieldUse field) =>
        HasCacheName(field.Name) || (field.Type == "Verse.DebugSettings" && field.Name == "godMode");

    private static bool IsJobCreation(Call call) =>
        (call.Type == "Verse.JobMaker" && call.Name == "MakeJob") ||
        (call.Type == "Verse.AI.Job" && call.Name == ".ctor");
}
