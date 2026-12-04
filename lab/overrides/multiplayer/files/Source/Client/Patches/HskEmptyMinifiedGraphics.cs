using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskEmptyMinifiedGraphics
{
    static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.DeclaredMethod(typeof(MinifiedThing), "DrawAt");
        yield return AccessTools.DeclaredMethod(typeof(MinifiedThing), "Print");
    }

    // Leave any repair or cleanup of the invalid container to the shared simulation.
    static bool Prefix(MinifiedThing __instance) => __instance.InnerThing?.def != null;
}
