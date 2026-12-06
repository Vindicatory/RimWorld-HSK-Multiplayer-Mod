using System.Linq;
using HarmonyLib;

namespace Multiplayer.Client.Patches;

internal static class HskWhileYoureUpCompatibility
{
    internal const string Owner = "CodeOptimist.WhileYoureUp";

    internal static int RemoveLocalSimulationHooks(Harmony harmony)
    {
        // Opportunistic hauling uses render frames and transient storage caches to choose jobs.
        var targets = Harmony.GetAllPatchedMethods()
            .Where(target => Harmony.GetPatchInfo(target)?.Owners.Contains(Owner) == true).ToArray();
        foreach (var target in targets)
            harmony.Unpatch(target, HarmonyPatchType.All, Owner);
        return targets.Length;
    }
}
