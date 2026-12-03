using System;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch(typeof(Building), nameof(Building.DeconstructibleBy))]
internal static class HskWreckSalvagePatch
{
    private static readonly Type landedPod = AccessTools.TypeByName("SK.DropPodLanded");

    static bool Prepare() => landedPod != null;

    static void Postfix(Building __instance, ref AcceptanceReport __result)
    {
        if (Multiplayer.Client == null || __result.Accepted || __instance.def.building is not { } properties)
            return;

        // These two unclaimable HSK wrecks are salvage even when a peer has no owner for the wreck.
        if (HskRecordedDesyncFixes.AllowsWreckSalvage(__instance.def.defName, landedPod.IsInstanceOfType(__instance),
            properties.IsDeconstructible, __instance.def.Claimable))
            __result = true;
    }
}
