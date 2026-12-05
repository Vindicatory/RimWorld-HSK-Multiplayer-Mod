using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Desyncs;
using Verse;
using Verse.AI;

namespace Multiplayer.Client.Patches;

internal static class HskLoadoutDecisions
{
    private static readonly ConditionalWeakTable<Job, string> decisions = new();
    internal static string Describe(Job job) => job != null && decisions.TryGetValue(job, out var text) ? text : "";

    [HarmonyPatch]
    internal static class Counts
    {
        static MethodBase TargetMethod() => AccessTools.TypeByName("CombatExtended.Utility_HoldTracker") is Type type
            ? AccessTools.DeclaredMethod(type, "GetStorageByThingDef") : null;
        static bool Prepare() => TargetMethod() != null;
        static void Postfix(IDictionary __result)
        {
            if (Multiplayer.Client != null && !Multiplayer.InInterface && __result != null)
                HskEquipmentSelection.OrderCounts(__result, key => ((ThingDef)key).defName);
        }
    }

    [HarmonyPatch]
    internal static class LoadoutJob
    {
        static MethodBase TargetMethod() => AccessTools.TypeByName("CombatExtended.JobGiver_UpdateLoadout") is Type type
            ? AccessTools.DeclaredMethod(type, "GetUpdateLoadoutJob") : null;
        static bool Prepare() => TargetMethod() != null;
        static void Postfix(Pawn __0, Job __result)
        {
            if (__result == null || !HskCandidateDiagnostics.Collecting) return;
            var inventory = __0.inventory?.innerContainer;
            string items = inventory == null ? "-" : string.Join(",", inventory.Select(t => $"{t.thingIDNumber}:{t.def.defName}*{t.stackCount}"));
            var target = __result.targetA.Thing;
            decisions.Remove(__result);
            decisions.Add(__result, $" source=CE.UpdateLoadout selectedTick={TickPatch.Timer} primary={__0.equipment?.Primary?.thingIDNumber} selected={target?.def.defName}#{target?.thingIDNumber} count={__result.count} inventory=[{items}]");
        }
    }

    [HarmonyPatch]
    internal static class RaidEquipment
    {
        static MethodBase TargetMethod() => AccessTools.TypeByName("SkyMind.MapComponent_SkyAI") is Type type
            ? AccessTools.DeclaredMethod(type, "EnsureHasWeapon") : null;
        static bool Prepare() => TargetMethod() != null;
        static bool Prefix(Pawn __0)
        {
            if (Multiplayer.Client == null) return true;
            var contents = __0?.inventory?.innerContainer;
            var gear = __0?.equipment;
            var weapon = HskEquipmentSelection.Primary(__0?.mindState != null && gear != null && gear.Primary == null,
                contents, t => t is ThingWithComps eq && eq.def.equipmentType == EquipmentType.Primary &&
                    eq.GetComp<CompEquippable>() != null && !eq.Destroyed, t => t.thingIDNumber);
            if (weapon == null) return false;
            if (contents.Take(weapon, 1) is ThingWithComps taken)
            {
                try { gear.AddEquipment(taken); }
                finally { if (!taken.Destroyed && taken.holdingOwner == null && !taken.Spawned) contents.TryAdd(taken); }
            }
            return false;
        }
    }
}
