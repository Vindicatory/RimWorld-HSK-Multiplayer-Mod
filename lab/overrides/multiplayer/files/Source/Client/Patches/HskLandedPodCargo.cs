using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskLandedPodCargo
{
    private static readonly Type landed = AccessTools.TypeByName("SK.DropPodLanded");
    private static readonly FieldInfo cargo = landed == null ? null : AccessTools.DeclaredField(landed, "cargo");

    internal static bool StockForSalvage(Building pod, Thing item)
    {
        if (landed?.IsInstanceOfType(pod) != true || cargo?.GetValue(pod) is not ActiveDropPodInfo payload ||
            !payload.innerContainer.TryAdd(item, canMergeWithExistingStacks: false))
            return false;
        payload.openDelay = int.MaxValue;
        return true;
    }

    [HarmonyPatch]
    private static class Spawn
    {
        static bool Prepare() => cargo?.FieldType == typeof(ActiveDropPodInfo);
        static MethodBase TargetMethod() => AccessTools.DeclaredMethod(landed, "SpawnSetup", new[] { typeof(Map), typeof(bool) });

        static void Prefix(object __instance)
        {
            // Directly placed wrecks and older saves can lack the cargo assigned by the arrival event.
            if (cargo.GetValue(__instance) == null)
                cargo.SetValue(__instance, new ActiveDropPodInfo());
        }
    }

    [HarmonyPatch]
    private static class Deploy
    {
        static bool Prepare() => cargo?.FieldType == typeof(ActiveDropPodInfo);
        static MethodBase TargetMethod() => AccessTools.DeclaredMethod(landed, "Deploy", new[] { typeof(Map) });
        static bool Prefix(object __instance, Map __0) => __0 != null &&
            cargo.GetValue(__instance) is ActiveDropPodInfo { innerContainer: not null };
    }
}
