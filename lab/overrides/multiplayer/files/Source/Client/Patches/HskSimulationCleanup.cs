using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Client.Patches;

[HarmonyPatch(typeof(LordJob_Ritual), nameof(LordJob_Ritual.EndPawnJobOnCleanup))]
internal static class HskRitualCleanup
{
    private static bool Prefix(LordJob_Ritual __instance, ref bool __result)
    {
        if (Multiplayer.session == null || __instance.assignments != null) return true;

        // Bestowing and other assignment-free rituals use the base lord cleanup policy.
        __result = true;
        return false;
    }
}

[HarmonyPatch(typeof(Pawn_PathFollower), "PatherFailed")]
internal static class HskJoblessPathCleanup
{
    private static bool Prefix(Pawn_PathFollower __instance, Pawn ___pawn)
    {
        if (Multiplayer.session == null || ___pawn.jobs?.curDriver != null) return true;

        __instance.StopDead();
        return false;
    }
}
