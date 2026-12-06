using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse.AI;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskSeedSowing
{
    static bool Prepare() => TargetMethod() != null;

    static MethodBase TargetMethod() =>
        AccessTools.TypeByName("SeedsPlease.JobDriver_PlantSowWithSeeds") is { } driver
            ? AccessTools.DeclaredMethod(driver, "SowSeedToil")
            : null;

    static void Postfix(Toil __result)
    {
        var tick = __result.tickAction;
        __result.tickAction = () =>
        {
            var actor = __result.actor;
            var job = actor.jobs.curJob;
            if (job == null)
                return;
            if (job.targetC.Thing is Plant { Spawned: true } plant && plant.Map == actor.Map)
            {
                tick();
                return;
            }

            // The original tick consumes seed before it draws the plant on its map.
            // Clear the stale target so the finish action cannot act on it after cancellation.
            job.targetC = default;
            actor.jobs.EndCurrentJob(JobCondition.Incompletable);
        };
    }
}
