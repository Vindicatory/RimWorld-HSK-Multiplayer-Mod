using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskSnapOutJobSafety
{
    private static readonly System.Type settingsOwner = AccessTools.TypeByName("SnapOut.SOMod");
    private static readonly PropertyInfo settingsProperty = settingsOwner == null ? null : AccessTools.Property(settingsOwner, "Settings");
    private static readonly FieldInfo settingsField = settingsOwner == null ? null : AccessTools.Field(settingsOwner, "Settings");

    static bool Prepare() => settingsOwner != null;

    static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (string typeName in new[] { "JobDriver_GoToSafety", "JobDriver_ActuallyRecover" })
            if (AccessTools.TypeByName("SnapOut." + typeName) is { } type &&
                AccessTools.DeclaredMethod(type, "MakeNewToils") is { } method)
                yield return method;
    }

    static bool Prefix(JobDriver __instance, MethodBase __originalMethod, ref IEnumerable<Toil> __result)
    {
        if (Multiplayer.Client == null && !Multiplayer.reloading)
            return true;

        __result = __originalMethod.DeclaringType.Name == "JobDriver_GoToSafety"
            ? SafetyToils(__instance) : RecoveryToils(__instance);
        return false;
    }

    private static IEnumerable<Toil> SafetyToils(JobDriver driver)
    {
        var pawn = driver.pawn;
        var job = driver.job;
        job.targetB = pawn;
        var move = Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.ClosestTouch);
        var startPath = move.initAction;
        move.initAction = () =>
        {
            // The path target is saved with the job. Room lookup happens when the toil starts.
            if (!job.targetA.IsValid)
            {
                var map = pawn.Map;
                job.targetA = map != null && pawn.ownership?.OwnedRoom is { } room
                    ? room.Cells.Where(cell => cell.Standable(map)).OrderBy(cell => cell.DistanceToSquared(pawn.Position))
                        .ThenBy(cell => cell.x).ThenBy(cell => cell.z).FirstOrFallback(pawn.Position)
                    : pawn.Position;
            }
            startPath();
        };
        yield return move;

        var wait = Toils_General.Wait(Rand.RangeSeeded(1750, 3500, Gen.HashCombineInt(pawn.thingIDNumber, job.loadID)));
        wait.socialMode = RandomSocialMode.Off;
        yield return wait;
    }

    private static IEnumerable<Toil> RecoveryToils(JobDriver driver)
    {
        yield return Toils_General.Wait(1);
        yield return Toils_General.Do(() =>
        {
            var pawn = driver.pawn;
            if (pawn.MentalState is not { } mentalState)
                return;

            mentalState.RecoverFromState();
            var settings = settingsProperty?.GetValue(null) ?? settingsField?.GetValue(null);
            if (settings != null && (AccessTools.Property(settings.GetType(), "DisableCath")?.GetValue(settings) ??
                AccessTools.Field(settings.GetType(), "DisableCath")?.GetValue(settings)) is true)
                pawn.needs?.mood?.thoughts?.memories?.RemoveMemoriesOfDef(ThoughtDefOf.Catharsis);
            pawn.jobs.ClearQueuedJobs();
        });
    }
}
