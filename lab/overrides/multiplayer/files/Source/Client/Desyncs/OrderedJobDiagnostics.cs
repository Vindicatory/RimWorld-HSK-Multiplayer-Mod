using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace Multiplayer.Client.Desyncs;

[HarmonyPatch]
internal static class OrderedJobDiagnostics
{
    private const int MaxLines = 128;
    private static readonly List<string> pending = new();
    private static SyncCoordinator owner;
    private static Pawn orderedPawn;

    static MethodBase TargetMethod() => AccessTools.DeclaredMethod(typeof(JobDriver), "CheckCurrentToilEndOrFail");

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var invoke = AccessTools.DeclaredMethod(typeof(Func<JobCondition>), nameof(Func<JobCondition>.Invoke));
        var evaluate = AccessTools.DeclaredMethod(typeof(OrderedJobDiagnostics), nameof(Evaluate));
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(invoke))
            {
                var driver = new CodeInstruction(OpCodes.Ldarg_0);
                driver.labels.AddRange(instruction.labels);
                driver.blocks.AddRange(instruction.blocks);
                yield return driver;
                yield return new CodeInstruction(OpCodes.Call, evaluate);
            }
            else
            {
                yield return instruction;
            }
        }
    }

    internal static void RecordOrder(Pawn pawn, Job job)
    {
        var sync = Multiplayer.game?.sync;
        if (sync?.ShouldCollect != true || Multiplayer.GameComp?.debugMode != true || pawn == null || job == null)
            return;

        if (owner != sync)
        {
            pending.Clear();
            owner = sync;
        }
        orderedPawn = pawn;
        Add($"sync={TickPatch.Timer} mapTick={Find.TickManager.TicksGame} pawn={pawn.thingIDNumber} order={DescribeJob(job)} previous={DescribeJob(pawn.CurJob)}");
        if (job.targetA.Thing is Building building)
            Add($"sync={TickPatch.Timer} pawnFaction={pawn.Faction?.loadID ?? -1} buildingFaction={building.Faction?.loadID ?? -1} godMode={DebugSettings.godMode} spawned={building.Spawned}");
    }

    [HarmonyPatch(typeof(Pawn_PathFollower), nameof(Pawn_PathFollower.PatherTick))]
    private static class PathSample
    {
        static void Prefix(Pawn_PathFollower __instance, Pawn ___pawn)
        {
            int tick = TickPatch.Timer;
            if (Multiplayer.GameComp?.logDesyncTraces != true || ___pawn.Faction?.IsPlayer != true ||
                !___pawn.RaceProps.Humanlike || !HskJobTraceBuffer.ShouldSamplePath(tick, __instance.Moving, __instance.nextCellCostLeft) ||
                Multiplayer.game?.sync is not { ShouldCollect: true } sync)
                return;

            var stance = ___pawn.stances?.curStance;
            sync.RecordPawnPath(tick, ___pawn.thingIDNumber, FormattableString.Invariant(
                $"path sync={tick} mapTick={Find.TickManager.TicksGame} pawn={___pawn.thingIDNumber} position={___pawn.Position} moving={__instance.Moving} next={__instance.nextCell} cost={__instance.nextCellCostLeft:R}/{__instance.nextCellCostTotal:R} nodes={__instance.curPath?.NodesLeftCount ?? -1} collision={__instance.WillCollideNextCell} stance={stance?.GetType().Name} stanceLeft={(stance as Stance_Busy)?.ticksLeft} destination={DescribeTarget(__instance.Destination)} job={DescribeJob(___pawn.CurJob)}"));
        }
    }

    private static JobCondition Evaluate(Func<JobCondition> condition, JobDriver driver)
    {
        var result = condition();
        if (orderedPawn != null && driver.pawn == orderedPawn && owner == Multiplayer.game?.sync && pending.Count < MaxLines)
        {
            var method = condition.Method;
            Add($"sync={TickPatch.Timer} pawn={driver.pawn.thingIDNumber} job={DescribeJob(driver.job)} driver={driver.GetType().Name} condition={method.DeclaringType?.FullName}.{method.Name} result={result}");
        }
        return result;
    }

    internal static void Commit(SyncCoordinator sync, ClientSyncOpinion opinion)
    {
        if (owner != sync)
            return;

        var lines = opinion.orderedJobChecks ??= new List<string>();
        foreach (string line in pending)
        {
            if (lines.Count == MaxLines)
                lines.RemoveAt(0);
            lines.Add(line);
        }
        pending.Clear();
        orderedPawn = null;
        owner = null;
    }

    private static void Add(string line)
    {
        if (pending.Count < MaxLines)
            pending.Add(line);
    }

    private static string DescribeJob(Job job) =>
        job == null ? "-" : $"{job.def?.defName}#{job.loadID} A={DescribeTarget(job.targetA)} B={DescribeTarget(job.targetB)}" +
            (job.bill == null ? "" : $" bill={job.bill.recipe?.defName}#{job.bill.loadID} retry={job.bill.nextTickToSearchForIngredients}") +
            (job.haulOpportunisticDuplicates ? $" duplicates=True remaining={job.count}" : "");

    private static string DescribeTarget(LocalTargetInfo target) =>
        target.Thing is { } thing ? $"{thing.def?.defName}#{thing.thingIDNumber}"
            : target.IsValid ? $"{target.Cell.x},{target.Cell.z}" : "-";

    internal static string Format(IReadOnlyList<string> lines) =>
        lines == null || lines.Count == 0 ? string.Empty
            : "\n\n=== Ordered job conditions ===\n" + string.Join("\n", lines);
}
