using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskWorkSelection
{
    private static bool Shared => Multiplayer.Client != null || Multiplayer.reloading;

    [HarmonyPatch(typeof(RegionProcessorClosestThingReachable), "RegionProcessor")]
    internal static class NearbyStacks
    {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var lookup = AccessTools.DeclaredMethod(typeof(ListerThings), nameof(ListerThings.ThingsMatching),
                new[] { typeof(ThingRequest) });
            var stable = AccessTools.DeclaredMethod(typeof(NearbyStacks), nameof(Candidates));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(lookup))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = stable;
                }
                yield return instruction;
            }
        }

        // The nearest-stack search keeps the first eligible candidate at equal distance.
        private static List<Thing> Candidates(ListerThings lister, ThingRequest request)
        {
            var things = lister.ThingsMatching(request);
            if (!Shared || request.group != ThingRequestGroup.HaulableAlways || things.Count < 2)
                return things;
            return things.OrderBy(t => t.thingIDNumber).ToList();
        }
    }

    [HarmonyPatch]
    internal static class LiveIngredients
    {
        static MethodBase TargetMethod() =>
            AccessTools.TypeByName("PerformanceFish.JobSystem.WorkGiver_DoBillPrepatches+TryFindBestIngredientsHelper_InnerDelegate_Patch")
                is { } type ? AccessTools.DeclaredMethod(type, "ReplacementBody") : null;

        static bool Prepare() => TargetMethod() != null;

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var bypass = AccessTools.DeclaredMethod(__originalMethod.DeclaringType, "HasNoFilters");
            var useLive = AccessTools.DeclaredMethod(typeof(LiveIngredients), nameof(UseLive));
            foreach (var instruction in instructions)
            {
                yield return instruction;
                // Fish's fallback still runs the original bill validator on every candidate.
                if (instruction.Calls(bypass))
                    yield return new CodeInstruction(OpCodes.Call, useLive);
            }
        }

        private static bool UseLive(bool original) => original || Shared;
    }

    [HarmonyPatch(typeof(WorkGiver_DoBill), "TryFindBestBillIngredientsInSet")]
    internal static class IngredientOrder
    {
        static void Prefix(List<Thing> availableThings, IntVec3 rootCell, ref bool alreadySorted)
        {
            if (!Shared || alreadySorted || availableThings.Count < 2) return;
            // Preserve medical priority and the native distance rule for non-mixing recipes.
            availableThings.Sort((a, b) =>
            {
                int distance = (a.PositionHeld - rootCell).LengthHorizontalSquared
                    .CompareTo((b.PositionHeld - rootCell).LengthHorizontalSquared);
                return distance != 0 ? distance : a.thingIDNumber.CompareTo(b.thingIDNumber);
            });
            alreadySorted = true;
        }
    }

    [HarmonyPatch(typeof(WorkGiver_DoBill), "StartOrResumeBillJob")]
    internal static class IngredientRetry
    {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var retry = AccessTools.Field(typeof(Bill), nameof(Bill.nextTickToSearchForIngredients));
            var set = AccessTools.DeclaredMethod(typeof(IngredientRetry), nameof(SetRetry));
            foreach (var instruction in instructions)
            {
                if (instruction.StoresField(retry))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = set;
                }
                yield return instruction;
            }
        }

        private static void SetRetry(Bill bill, int tick)
        {
            if (!Shared || !Multiplayer.InInterface)
                bill.nextTickToSearchForIngredients = tick;
        }
    }

    [HarmonyPatch(typeof(Bill), nameof(Bill.ExposeData))]
    internal static class RetryCheckpoint
    {
        static void Postfix(Bill __instance)
        {
            if (Shared)
                Scribe_Values.Look(ref __instance.nextTickToSearchForIngredients, "hskIngredientRetryTick", 0);
        }
    }
}
