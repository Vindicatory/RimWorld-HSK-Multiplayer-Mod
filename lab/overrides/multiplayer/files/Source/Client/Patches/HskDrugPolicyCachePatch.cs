using System;
using System.Reflection;
using HarmonyLib;

namespace Multiplayer.Client.Patches;

internal static class HskDrugPolicyCachePatch
{
    private static readonly Type optimizer = AccessTools.TypeByName("PerformanceOptimizer.Optimization_PawnUtility_IsTeetotaler");
    private static readonly MethodInfo cachePrefix = optimizer == null ? null : AccessTools.DeclaredMethod(optimizer, "Prefix");
    private static readonly MethodInfo cachePostfix = optimizer == null ? null : AccessTools.DeclaredMethod(optimizer, "Postfix");
    private static bool Bypass => Multiplayer.Client != null || Multiplayer.reloading;

    [HarmonyPatch]
    internal static class Read
    {
        static bool Prepare() => cachePrefix?.ReturnType == typeof(bool) && cachePostfix != null;

        static MethodBase TargetMethod() => cachePrefix;

        static bool Prefix(ref bool __result)
        {
            if (!Bypass)
                return true;

            // Return true to Harmony's outer patch so it executes the original drug policy query.
            __result = true;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class Write
    {
        static bool Prepare() => cachePrefix?.ReturnType == typeof(bool) && cachePostfix != null;

        static MethodBase TargetMethod() => cachePostfix;

        // A bypassed read does not supply a cache entry for the write to update.
        static bool Prefix() => !Bypass;
    }
}
