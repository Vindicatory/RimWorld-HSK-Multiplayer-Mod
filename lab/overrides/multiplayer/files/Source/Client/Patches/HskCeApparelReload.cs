using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Utility;
using Verse;
using Verse.AI;

namespace Multiplayer.Client.Patches;

internal static class HskCeApparelReload
{
    private static Job PrepareReload(Pawn pawn, CompApparelReloadable gear, Thing selectedAmmo)
    {
        if (pawn?.Map is not { } map || gear?.Wearer != pawn || selectedAmmo == null || selectedAmmo.def != gear.AmmoDef || !gear.NeedsReload(true))
            return null;
        int count = HskEquipmentSelection.ReloadCount(selectedAmmo.stackCount, gear.MaxAmmoNeeded(true));
        if (count < gear.MinAmmoNeeded(true)) return null;

        var ammo = selectedAmmo;
        if (!ammo.Spawned && (pawn.inventory?.innerContainer is not { } inventory || !inventory.Contains(ammo) ||
            !inventory.TryDrop(ammo, pawn.Position, map, ThingPlaceMode.Near, count, out ammo)))
            return null;
        if (ammo?.Spawned != true || ammo.Map != map) return null;

        var job = JobGiver_Reload.MakeReloadJob(gear, new List<Thing> { ammo });
        if (job != null)
            job.count = HskEquipmentSelection.ReloadCount(job.count, count);
        return job;
    }

    [HarmonyPatch]
    private static class InventoryOrder
    {
        static MethodBase TargetMethod() => AccessTools.TypeByName("CombatExtended.ITab_Inventory") is { } tab
            ? AccessTools.DeclaredMethod(tab, "SyncedReloadApparel", new[] { typeof(Pawn), typeof(Apparel), typeof(Thing) })
            : null;

        static bool Prepare() => TargetMethod() != null;

        static bool Prefix(Pawn __0, Apparel __1, Thing __2)
        {
            if (!Multiplayer.ExecutingCmds) return true;
            var job = PrepareReload(__0, __1?.GetComp<CompApparelReloadable>(), __2);
            if (job != null)
                __0.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            return false;
        }
    }

    [HarmonyPatch]
    private static class WornArmorOrder
    {
        static MethodBase TargetMethod() => AccessTools.TypeByName(
            "CombatExtended.HarmonyCE.Harmony_CompApparelVerbOwner_Charged_CompygetWornGizmosExtra") is { } control
            ? AccessTools.DeclaredMethod(control, "TryReloadArmor", new[] { typeof(CompApparelReloadable) })
            : null;

        static bool Prepare() => TargetMethod() != null;

        static bool Prefix(CompApparelReloadable __0)
        {
            if (!Multiplayer.ExecutingCmds) return true;
            if (__0?.Wearer is not { Map: not null } pawn || !__0.NeedsReload(true)) return false;

            int minimum = __0.MinAmmoNeeded(true);
            var inventory = pawn.inventory?.innerContainer;
            var ammo = inventory == null ? null : HskEquipmentSelection.Primary(true, inventory,
                item => item.def == __0.AmmoDef && item.stackCount >= minimum, item => item.thingIDNumber);
            var job = PrepareReload(pawn, __0, ammo);
            if (job == null && ReloadableUtility.FindEnoughAmmo(pawn, pawn.Position, __0, forceReload: true) is { Count: > 0 } ground)
                job = JobGiver_Reload.MakeReloadJob(__0, ground);
            if (job != null)
                pawn.jobs.StartJob(job, JobCondition.InterruptForced, null, pawn.CurJob?.def != job.def);
            return false;
        }
    }

    [HarmonyPatch(typeof(JobGiver_Reload), nameof(JobGiver_Reload.MakeReloadJob))]
    private static class ValidateReloadTargets
    {
        static bool Prefix(IReloadableComp __0, ref List<Thing> __1, ref Job __result)
        {
            if (Multiplayer.Client == null || Multiplayer.InInterface) return true;
            if (__0?.ReloadableThing?.MapHeld is { } map)
            {
                var ammo = HskEquipmentSelection.ReloadTargets(__1,
                    item => item.Spawned && item.Map == map && item.def == __0.AmmoDef && item.stackCount > 0,
                    item => item.stackCount, __0.MinAmmoNeeded(true));
                if (ammo != null)
                {
                    __1 = ammo;
                    return true;
                }
            }
            __result = null;
            return false;
        }
    }
}
