using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskHaulCandidates
{
    private static readonly Func<ListerHaulables, Thing, bool> IsHaulable =
        AccessTools.MethodDelegate<Func<ListerHaulables, Thing, bool>>(
            AccessTools.DeclaredMethod(typeof(ListerHaulables), "ShouldBeHaulable"));

    private static bool Shared => Multiplayer.Client != null && !Multiplayer.InInterface;

    private static IEnumerable<Thing> LiveCandidates(Map map)
    {
        // The incremental haulables list depends on which storage groups have been refreshed since loading.
        foreach (var thing in map.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver))
            if (thing.Spawned && IsHaulable(map.listerHaulables, thing))
                yield return thing;
    }

    [HarmonyPatch(typeof(WorkGiver_Haul), nameof(WorkGiver_Haul.PotentialWorkThingsGlobal))]
    internal static class Candidates
    {
        static bool Prefix(Pawn pawn, ref IEnumerable<Thing> __result)
        {
            if (!Shared)
                return true;

            // Some closest-thing searches keep the first candidate at equal distance.
            __result = LiveCandidates(pawn.Map).OrderBy(thing => thing.thingIDNumber);
            return false;
        }
    }

    [HarmonyPatch(typeof(WorkGiver_Haul), nameof(WorkGiver_Haul.ShouldSkip))]
    internal static class Skip
    {
        [HarmonyPriority(Priority.Last)]
        static bool Prefix(Pawn pawn, ref bool __result)
        {
            if (!Shared)
                return true;

            __result = !Enumerable.Any(LiveCandidates(pawn.Map));
            return false;
        }
    }
}
