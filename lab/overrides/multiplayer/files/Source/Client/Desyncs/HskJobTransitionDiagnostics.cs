using System;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace Multiplayer.Client.Desyncs;

internal static class HskJobTransitionDiagnostics
{
    [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.JobTrackerTick))]
    private static class Tracker
    {
        static void Prefix(Pawn_JobTracker __instance) => Record(__instance, "tick");
    }

    [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.EndCurrentJob))]
    private static class End
    {
        [HarmonyPriority(Priority.First)]
        static void Prefix(Pawn_JobTracker __instance, JobCondition condition, bool startNewJob) =>
            Record(__instance, "end", condition, startNewJob);
    }

    private static void Record(Pawn_JobTracker tracker, string phase, JobCondition? condition = null, bool? startNewJob = null)
    {
        var sync = Multiplayer.game?.sync;
        if (sync?.ShouldCollect != true || sync.currentOpinion is not { } opinion ||
            Multiplayer.GameComp?.debugMode != true || tracker.pawn is not { Spawned: true } pawn)
            return;

        try
        {
            var job = tracker.curJob;
            var driver = tracker.curDriver;
            var path = pawn.pather;
            var stance = pawn.stances?.curStance;
            var tick = TickPatch.Timer;
            var line = $"tick={tick} mapTick={Find.TickManager.TicksGame} {phase} pawn={pawn.thingIDNumber} pos={pawn.Position} draft={pawn.Drafted} " +
                $"job={job?.def?.defName}#{job?.loadID} ended={condition} restart={startNewJob} target={job?.targetA.Thing?.thingIDNumber} " +
                $"driver={driver?.GetType().Name} toil={driver?.CurToilIndex} next={driver?.nextToilIndex} left={driver?.ticksLeftThisToil} " +
                $"advance={driver?.wantBeginNextToil} stance={stance?.GetType().Name} stanceLeft={(stance as Stance_Busy)?.ticksLeft} " +
                $"moving={path?.Moving} pathNext={path?.nextCell} nextJob={Find.UniqueIDsManager.nextJobID} rng={Rand.StateCompressed}";
            (opinion.jobTransitions ??= new HskJobTraceBuffer()).Add(tick, pawn.thingIDNumber, line);
        }
        catch (Exception exception)
        {
            Log.WarningOnce($"HSK Lab could not capture a job transition: {exception}", 64782151);
        }
    }
}
