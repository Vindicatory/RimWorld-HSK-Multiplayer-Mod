using System.Diagnostics;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Desyncs;

[HarmonyPatch(typeof(UniqueIDsManager), nameof(UniqueIDsManager.GetNextThingID))]
internal static class HskIsolatedThingAllocation
{
    static void Postfix(int __result)
    {
        if (__result <= 0 || Rand.stateStack.Count <= 1 || !HskCandidateDiagnostics.Collecting) return;
        var frames = new StackTrace(1, false).GetFrames();
        if (frames == null) return;
        var callers = frames.Take(10).Select(frame => frame.GetMethod()).Select(method => $"{method.DeclaringType?.Name}.{method.Name}");
        HskCandidateDiagnostics.Observe($"isolatedThingId={__result} path={string.Join(" > ", callers)}");
    }
}
