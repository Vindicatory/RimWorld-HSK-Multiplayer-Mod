using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using HarmonyLib;

namespace Multiplayer.Client.Patches;

internal static class HskPerformanceOptimizerIsolation
{
    [HarmonyPatch, EarlyPatch]
    internal static class ApplyOptimization
    {
        private static readonly MethodInfo apply = AccessTools.TypeByName("PerformanceOptimizer.Optimization") is { } optimizer
            ? AccessTools.DeclaredMethod(optimizer, "Apply")
            : null;
        private static readonly bool reviewed = apply != null && IsReviewed(apply.DeclaringType.Assembly);

        static bool Prepare() => apply != null;
        static MethodBase TargetMethod() => apply;

        static void Prefix(object __instance, ref bool ___enabled)
        {
            // Run the original Apply so it also removes any patches installed by this instance.
            ___enabled = LimitSetting(___enabled, __instance.GetType().FullName, reviewed);
        }
    }

    [HarmonyPatch, EarlyPatch]
    internal static class OverviewLetter
    {
        private static readonly MethodInfo postfix = AccessTools.TypeByName("PerformanceOptimizer.Map_FinalizeInit") is { } hook
            ? AccessTools.DeclaredMethod(hook, "Postfix")
            : null;

        static bool Prepare() => postfix != null;
        static MethodBase TargetMethod() => postfix;
        static bool Prefix() => false;
    }

    [HarmonyPatch, EarlyPatch]
    internal static class AllowToolRegistration
    {
        private static readonly MethodInfo initialize = AccessTools.TypeByName("PerformanceOptimizer.PerformanceOptimizerSettings") is { } settings
            ? AccessTools.DeclaredMethod(settings, "Initialize")
            : null;

        static bool Prepare() => initialize != null;
        static MethodBase TargetMethod() => initialize;

        static void Postfix()
        {
            // The optimizer's static constructor installs this outside its options.
            var controller = AccessTools.TypeByName("AllowTool.Context.DesignatorContextMenuController");
            if (controller == null)
                return;
            var harmony = new Harmony("multiplayer");
            foreach (var method in AccessTools.GetDeclaredMethods(controller))
            {
                if (method.Name != "RegisterReverseDesignatorPair" || Harmony.GetPatchInfo(method) is not { } patches)
                    continue;
                foreach (var patch in patches.Finalizers)
                    if (patch.PatchMethod.DeclaringType?.FullName == "PerformanceOptimizer.ModCompatUtility")
                        harmony.Unpatch(method, patch.PatchMethod);
            }
        }
    }

    internal static bool LimitSetting(bool requested, string typeName, bool reviewed) =>
        requested && reviewed && HskPerformanceOptimizerPolicy.Allows(typeName);

    private static bool IsReviewed(Assembly assembly)
    {
        try
        {
            if (string.IsNullOrEmpty(assembly.Location))
                return false;
            using var file = File.OpenRead(assembly.Location);
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "") == HskPerformanceOptimizerPolicy.ReviewedSha256;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }
}
