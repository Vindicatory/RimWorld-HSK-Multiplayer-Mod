using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskHaulCandidates
{
    private static readonly string[] CorePriorityScanners =
        { "SK.WorkGiver_HaulPriorityHighPriorityOverride", "SK.WorkGiver_HaulPriorityMisc" };

    private static readonly Func<ListerHaulables, Thing, bool> IsHaulable =
        (Func<ListerHaulables, Thing, bool>)AccessTools.DeclaredMethod(
            typeof(ListerHaulables), "ShouldBeHaulable", new[] { typeof(Thing) })
            .CreateDelegate(typeof(Func<ListerHaulables, Thing, bool>));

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

    [HarmonyPatch]
    internal static class Skip
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(WorkGiver_Haul), nameof(WorkGiver_Haul.ShouldSkip));
            foreach (string name in CorePriorityScanners)
                if (AccessTools.TypeByName(name) is { } type &&
                    AccessTools.DeclaredMethod(type, nameof(WorkGiver_Haul.ShouldSkip)) is { } method)
                    yield return method;
        }

        [HarmonyPriority(Priority.Last)]
        static bool Prefix(Pawn pawn, ref bool __result)
        {
            if (!Shared)
                return true;

            __result = !Enumerable.Any(LiveCandidates(pawn.Map));
            return false;
        }
    }

    [HarmonyPatch]
    internal static class ModScanners
    {
        private static readonly MethodInfo CachedItems = AccessTools.DeclaredMethod(
            typeof(ListerHaulables), nameof(ListerHaulables.ThingsPotentiallyNeedingHauling));

        static bool Prepare() => Enumerable.Any(TargetMethods());

        static IEnumerable<MethodBase> TargetMethods()
        {
            if (AccessTools.TypeByName("RimWorld.JobGiver_Haul") is { } hauler &&
                AccessTools.DeclaredMethod(hauler, "TryGiveJob") is { } job)
                yield return job;
            foreach (string name in CorePriorityScanners.Prepend("PickUpAndHaul.WorkGiver_HaulToInventory"))
            {
                if (AccessTools.TypeByName(name) is { } type &&
                    AccessTools.DeclaredMethod(type, nameof(WorkGiver_Haul.PotentialWorkThingsGlobal)) is { } method &&
                    Enumerable.Any(PatchProcessor.GetOriginalInstructions(method), instruction => instruction.Calls(CachedItems)))
                    yield return method;
            }
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var replacement = AccessTools.DeclaredMethod(typeof(ModScanners), nameof(ReadItems));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(CachedItems))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = replacement;
                }
                yield return instruction;
            }
        }

        private static List<Thing> ReadItems(ListerHaulables lister) => Shared
            ? LiveCandidates(lister.map).OrderBy(thing => thing.thingIDNumber).ToList()
            : lister.ThingsPotentiallyNeedingHauling();
    }

    [HarmonyPatch]
    internal static class InventoryHaulTie
    {
        static bool Prepare() => TargetMethod() != null;

        static MethodBase TargetMethod() =>
            AccessTools.TypeByName("PickUpAndHaul.WorkGiver_HaulToInventory+ThingPositionComparer") is { } type
                ? AccessTools.DeclaredMethod(type, "Compare", new[] { typeof(Thing), typeof(Thing) }) : null;

        static void Postfix(Thing __0, Thing __1, ref int __result)
        {
            if (Shared && __result == 0)
                __result = __0.thingIDNumber.CompareTo(__1.thingIDNumber);
        }
    }

    [HarmonyPatch]
    internal static class UrgentHaul
    {
        static bool Prepare() => TargetMethod() != null;

        static MethodBase TargetMethod() => AccessTools.TypeByName("AllowTool.WorkGiver_HaulUrgently") is { } type
            ? AccessTools.DeclaredMethod(type, "GetHaulablesForPawn", new[] { typeof(Pawn) }) : null;

        static bool Prefix(Pawn __0, ref IReadOnlyList<Thing> __result)
        {
            if (!Shared)
                return true;

            var map = __0.Map;
            var urgent = DefDatabase<DesignationDef>.GetNamedSilentFail("HaulUrgentlyDesignation");
            __result = urgent == null ? Array.Empty<Thing>() : map.designationManager.AllDesignations
                .Where(designation => designation.def == urgent)
                .Select(designation => designation.target.Thing)
                .Where(thing => thing is { Spawned: true } && thing.Map == map && IsHaulable(map.listerHaulables, thing))
                .Distinct().OrderBy(thing => thing.thingIDNumber).ToArray();
            return false;
        }
    }
}
