using System.Reflection.Emit;

namespace HskLab.RngAudit;

public static partial class AssemblyAudit
{
    private static bool IsPawnGenerationDefField(FieldUse field) =>
        field.Type is "Verse.PawnKindDef" or "RimWorld.PawnKindDefOf" ||
        (field.Type == "RimWorld.FactionDef" && field.Name is "basicMemberKind" or "xenotypeSet" or "pawnGroupMakers");

    private static void FindPawnGeneration(Method[] methods, List<DeterminismFinding> findings)
    {
        var byKey = methods.ToLookup(method => method.Key);
        var writers = methods.Where(method => method.Input.ScanAsRoot && method.Key.Name is not (".ctor" or ".cctor"))
            .SelectMany(method => method.PawnDefAccesses
                .Where(instruction => instruction.Code == OpCodes.Stfld || instruction.Code == OpCodes.Stsfld)
                .Select(instruction => (Method: method, Instruction: instruction, Field: (FieldUse)instruction.Symbol!)))
            .ToArray();
        var writerKeys = writers.Select(writer => writer.Method.Key).ToHashSet();
        var directCallers = methods.SelectMany(method => method.Calls
            .Where(call => writerKeys.Contains(call.Target))
            .Select(call => (Caller: method, Target: ResolveTarget(byKey, method, call))))
            .ToLookup(edge => edge.Target, edge => edge.Caller);

        foreach (var (method, instruction, field) in writers)
        {
            var sourceOwner = new[] { method }.Concat(directCallers[method])
                .Select(caller => (Caller: caller, Source: PawnDefSource(caller)))
                .FirstOrDefault(entry => entry.Source != null);
            string origin = sourceOwner.Source == null
                ? "receiver needs review"
                : $"shared definition source {sourceOwner.Source} in {sourceOwner.Caller.FullName}";
            findings.Add(Finding("Pawn definition write", method, instruction.Offset, $"writes {field.FullName}; {origin}"));
        }

        var fields = writers.ToLookup(writer => writer.Field, writer => writer.Method.FullName);
        var callbacks = methods.Where(method => method.Details != null)
            .SelectMany(method => method.Details!.Instructions
                .Where(instruction => instruction.IsMethodPointer && instruction.Symbol is Call)
                .Select(instruction => (Owner: method, Target: ((Call)instruction.Symbol!).Target)))
            .ToLookup(edge => edge.Target, edge => edge.Owner);
        foreach (var method in methods)
        {
            var reads = method.PawnDefAccesses
                .Where(instruction => IsFieldRead(instruction.Code) && fields.Contains((FieldUse)instruction.Symbol!))
                .DistinctBy(instruction => (FieldUse)instruction.Symbol!).ToArray();
            if (reads.Length != 0)
            {
                var rng = FindPawnCall(method, byKey, IsRandom) ?? callbacks[method.Key]
                    .Select(owner => FindPawnCall(owner, byKey, IsRandom)).FirstOrDefault(path => path != null);
                if (rng != null)
                    foreach (var read in reads)
                    {
                        var field = (FieldUse)read.Symbol!;
                        string writtenBy = string.Join(", ", fields[field].Distinct(StringComparer.Ordinal).Take(4));
                        findings.Add(Finding("Pawn RNG dependency", method, read.Offset,
                            $"reads {field.FullName}, written by {writtenBy}; RNG path {rng}"));
                    }
            }

            if (PawnGenerationEntry(method) is not { } entry)
                continue;

            if (FindPawnCall(method, byKey, IsPawnGenerationCall) is { } path)
            {
                findings.Add(Finding("Pawn generation entry", method, 0, $"{entry}; generation path {path}"));
            }
            if (method.Input.ScanAsRoot && method.Calls.Any(call => call.Type == "Verse.Find" && call.Name == "get_CurrentMap"))
            {
                var impact = FindPawnCall(method, byKey, IsPawnRosterMutation) ?? FindPawnCall(method, byKey, IsRandom);
                if (impact != null)
                    findings.Add(Finding("Pawn local map dependency", method, 0,
                        $"{entry}; reads Verse.Find.get_CurrentMap; gameplay path {impact}"));
            }
            if (method.Input.ScanAsRoot && method.Details is { } details)
                foreach (var effect in details.Instructions.Where(instruction => instruction.IsCall &&
                    instruction.Symbol is Call call && call.Type is "RimWorld.FleckMaker" or "Verse.MoteMaker"))
                {
                    var call = (Call)effect.Symbol!;
                    if (ResolveTarget(byKey, method, call) is { } leaf &&
                        FindPawnCall(leaf, byKey, IsLocalCondition) is { } guard &&
                        FindPawnCall(leaf, byKey, IsRandom) is { } draws)
                    {
                        findings.Add(Finding("Pawn presentation RNG", method, effect.Offset,
                            $"{entry}; presentation guard {guard}; RNG path {draws}"));
                    }
                }
        }
    }

    private static string? PawnDefSource(Method method) =>
        method.Calls.FirstOrDefault(call =>
            (call.ClosedType?.Contains("Verse.PawnKindDef", StringComparison.Ordinal) == true) ||
            (call.Type == "Verse.PawnGenerationRequest" && call.Name == "get_KindDef"))?.ToString()
        ?? method.PawnDefAccesses.Where(instruction => IsFieldRead(instruction.Code))
            .Select(instruction => (FieldUse)instruction.Symbol!)
            .FirstOrDefault(field => field.Type == "RimWorld.PawnKindDefOf" || field.Name == "basicMemberKind")?.FullName;

    private static string? PawnGenerationEntry(Method method)
    {
        string name = method.FullName;
        if (name.Contains("StartingPawn", StringComparison.Ordinal))
            return "starter pawns";
        if (name.Contains("Raid", StringComparison.Ordinal) || name.Contains("PawnGroupKindWorker", StringComparison.Ordinal))
            return "raids or faction groups";
        if (name.Contains("Recruit", StringComparison.Ordinal) || name.Contains("WandererJoin", StringComparison.Ordinal) ||
            name.Contains("Refugee", StringComparison.Ordinal) || name.Contains("Joiner", StringComparison.Ordinal))
            return "recruits or join incidents";
        return null;
    }

    // The group worker dispatch is virtual. Its concrete generation methods have their own report rows.
    private static bool IsPawnGenerationCall(Call call) =>
        (call.Type == "Verse.PawnGenerator" && call.Name == "GeneratePawn") ||
        (call.Type == "RimWorld.PawnGroupMakerUtility" && call.Name == "GeneratePawns");

    private static bool IsPawnRosterMutation(Call call) =>
        call.Type == "RimWorld.Planet.WorldPawns" && call.Name is "RemovePawn" or "PassToWorld";

    private static string? FindPawnCall(Method root, ILookup<MethodKey, Method> methods, Func<Call, bool> matches)
    {
        var visited = new HashSet<Method> { root };
        var queue = new Queue<Method[]>();
        queue.Enqueue(new[] { root });
        while (queue.TryDequeue(out var path) && visited.Count <= 256)
        {
            var current = path[^1];
            foreach (var call in current.Calls)
            {
                if (matches(call))
                    return string.Join(" -> ", path.Select(method => method.FullName).Append(call.ToString()));
                if (path.Length < 5 && ResolveTarget(methods, current, call) is { } next && visited.Add(next))
                    queue.Enqueue(path.Append(next).ToArray());
            }
        }
        return null;
    }
}
