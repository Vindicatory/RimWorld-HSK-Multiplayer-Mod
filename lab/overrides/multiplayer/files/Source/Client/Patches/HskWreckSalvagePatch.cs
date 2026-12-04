using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskWreckSalvagePatch
{
    private static readonly Type landedPod = AccessTools.TypeByName("SK.DropPodLanded");

    static MethodBase TargetMethod() => AccessTools.DeclaredMethod(typeof(Building), nameof(Building.DeconstructibleBy),
        new[] { typeof(Faction) });

    // Bind the boolean overload from the pinned RimWorld runtime.
    static bool Prepare() => landedPod != null && TargetMethod() is MethodInfo { ReturnType: var result } && result == typeof(bool);

    static void Postfix(Building __instance, ref bool __result)
    {
        if (Multiplayer.Client == null || __result || __instance.def.building is not { } properties)
            return;

        // These two unclaimable HSK wrecks are salvage even when a peer has no owner for the wreck.
        if (HskRecordedDesyncFixes.AllowsWreckSalvage(__instance.def.defName, landedPod.IsInstanceOfType(__instance),
            properties.IsDeconstructible, __instance.def.Claimable))
            __result = true;
    }
}
