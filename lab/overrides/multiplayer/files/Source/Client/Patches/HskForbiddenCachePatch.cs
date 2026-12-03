using System.Reflection;
using HarmonyLib;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskForbiddenCachePatch
{
    private static readonly MethodInfo cacheScope = FindCacheScope();
    private static AccessTools.FieldRef<bool> cacheActive;

    private static MethodInfo FindCacheScope()
    {
        var type = AccessTools.TypeByName("PerformanceOptimizer.Optimization_ForbidUtility_IsForbidden");
        return type != null ? AccessTools.DeclaredMethod(type, "CheckCurrentToilEndOrFailPrefix") : null;
    }

    static bool Prepare()
    {
        if (cacheScope == null)
            return false;
        var flag = AccessTools.DeclaredField(cacheScope.DeclaringType, "checkCurrentToilEndOrFailIsRunning");
        if (flag?.IsStatic != true || flag.FieldType != typeof(bool))
            return false;
        cacheActive = AccessTools.StaticFieldRefAccess<bool>(flag);
        return true;
    }

    static MethodBase TargetMethod() => cacheScope;

    static bool Prefix()
    {
        if (Multiplayer.Client == null && !Multiplayer.reloading)
            return true;

        // This cache can return a value from a different local history of job checks.
        cacheActive() = false;
        return false;
    }
}
