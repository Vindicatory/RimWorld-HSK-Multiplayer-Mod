namespace HskLab.RngAudit;

public static partial class AssemblyAudit
{
    private static void FindJobInputRisks(Method[] methods, Method[] roots, List<DeterminismFinding> findings)
    {
        var byKey = methods.ToLookup(method => method.Key);
        foreach (var root in roots)
        {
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
                FindPawnCall(root, byKey, IsRandom) is { } rng)
            {
                findings.Add(Finding("Work eligibility RNG", root, 0,
                    $"the work scanner may call this method as an eligibility probe; RNG path {rng}"));
            }
        }
    }

    private static bool IsLocalJobInput(FieldUse field) =>
        HasCacheName(field.Name) || (field.Type == "Verse.DebugSettings" && field.Name == "godMode");

    private static bool IsJobCreation(Call call) =>
        (call.Type == "Verse.JobMaker" && call.Name == "MakeJob") ||
        (call.Type == "Verse.AI.Job" && call.Name == ".ctor");
}
