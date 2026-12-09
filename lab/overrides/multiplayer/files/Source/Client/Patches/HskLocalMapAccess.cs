using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskLocalMapAccess
{
    // The game can query Paused during PostMapInit before Multiplayer restores the map clock.
    internal static void ApplyPause(AsyncTimeComp clock, TimeSpeed? replaySpeed, ref bool paused)
    {
        if (clock != null)
            paused = clock.ActualRateMultiplier(replaySpeed ?? clock.DesiredTimeSpeed) == 0;
    }

    [HarmonyPatch]
    internal static class PreviewControls
    {
        static bool Prepare() => TargetMethods().Any();
        static IEnumerable<MethodBase> TargetMethods()
        {
            if (AccessTools.TypeByName("MapPreview.MapPreviewSettings") is not { } settings) yield break;
            foreach (string property in new[] { "PreviewEnabledNow", "ToolbarEnabledNow" })
                if (AccessTools.DeclaredPropertyGetter(settings, property) is { } getter) yield return getter;
        }

        static bool Prefix(ref bool __result)
        {
            if (Multiplayer.Client == null) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class HopperAlert
    {
        static MethodBase TargetMethod() => AccessTools.TypeByName("SK.Alert_MFNeedsHopper") is { } alert
            ? AccessTools.DeclaredMethod(alert, "GetReport", Type.EmptyTypes) : null;
        static bool Prepare() => TargetMethod() != null;
        static bool Prefix(ref AlertReport __result)
        {
            if (Multiplayer.Client == null || Find.CurrentMap != null) return true;
            __result = AlertReport.Inactive;
            return false;
        }
    }
}
