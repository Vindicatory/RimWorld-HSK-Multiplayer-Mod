using HarmonyLib;
using Verse.AI;

namespace Multiplayer.Client.Patches;

[HarmonyPatch(typeof(Job), nameof(Job.Clear))]
internal static class HskPooledInteractionJob
{
    // Vanilla initializes this on new jobs but leaves it behind when returning a job to the pool.
    private static void Postfix(Job __instance) => __instance.interactableIndex = -1;
}
