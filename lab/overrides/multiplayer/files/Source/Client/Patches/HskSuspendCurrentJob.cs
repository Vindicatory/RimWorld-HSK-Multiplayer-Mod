using HarmonyLib;
using Verse.AI;

namespace Multiplayer.Client.Patches;

[HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.SuspendCurrentJob))]
internal static class HskSuspendCurrentJob
{
    // Equipment fallback can run after the previous job has already ended.
    static bool Prefix(Pawn_JobTracker __instance) => __instance.curJob != null;
}
