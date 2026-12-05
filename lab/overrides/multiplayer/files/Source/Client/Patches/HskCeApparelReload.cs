using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskCeApparelReload
{
    private static MethodBase TargetMethod() => AccessTools.TypeByName("CombatExtended.ITab_Inventory") is { } tab
        ? AccessTools.DeclaredMethod(tab, "SyncedReloadApparel", new[] { typeof(Pawn), typeof(Apparel), typeof(Thing) })
        : null;

    private static bool Prepare() => TargetMethod() != null;

    private static bool Prefix(Pawn __0, Apparel __1, Thing __2)
    {
        if (!Multiplayer.ExecutingCmds) return true;
        if (__0?.Map == null || __1?.GetComp<CompApparelReloadable>() is not { } gear ||
            gear.Wearer != __0 || __2 == null || __2.def != gear.AmmoDef || !gear.NeedsReload(true))
            return false;

        int count = Math.Min(__2.stackCount, gear.MaxAmmoNeeded(true));
        if (count < gear.MinAmmoNeeded(true)) return false;
        var ammo = __2;
        if (!ammo.Spawned && (__0.inventory?.innerContainer is not { } inventory || !inventory.Contains(ammo) ||
            !inventory.TryDrop(ammo, __0.Position, __0.Map, ThingPlaceMode.Near, count, out ammo)))
            return false;
        if (ammo.Map != __0.Map) return false;

        // Vanilla reload jobs reserve and consume a queue of spawned ammunition stacks.
        var job = JobGiver_Reload.MakeReloadJob(gear, new List<Thing> { ammo });
        __0.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        return false;
    }
}
