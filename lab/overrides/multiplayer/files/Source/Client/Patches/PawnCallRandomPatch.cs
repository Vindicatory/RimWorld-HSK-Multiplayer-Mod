using HarmonyLib;
using Multiplayer.Client.Desyncs;
using Verse;

namespace Multiplayer.Client;

[HarmonyPatch(typeof(Pawn_CallTracker), nameof(Pawn_CallTracker.CallTrackerTick))]
internal static class PawnCallRandomPatch
{
    static void Prefix(Pawn_CallTracker __instance, out bool __state)
    {
        __state = false;
        if (Multiplayer.Client == null)
            return;

        // The local sound timer can differ after loading. Its draws must not advance the simulation RNG.
        Rand.PushState(Gen.HashCombineInt(__instance.pawn.thingIDNumber, Find.TickManager.TicksGame));
        DeferredStackTracing.ignoreTraces++;
        __state = true;
    }

    static void Finalizer(bool __state)
    {
        if (!__state)
            return;

        DeferredStackTracing.ignoreTraces--;
        Rand.PopState();
    }
}
