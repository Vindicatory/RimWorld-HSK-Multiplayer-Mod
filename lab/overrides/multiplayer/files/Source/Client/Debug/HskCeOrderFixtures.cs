using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareCeOrders(HskFullGameplay game, Map map, HskFixtureFootprint<IntVec3> footprint, List<Thing> created)
    {
        var site = CandidateCells(map).FirstOrFallback(cell => footprint.TryReserve(
            new CellRect(cell.x - 2, cell.z, 5, 1).Cells.Concat(new CellRect(cell.x - 1, cell.z + 1, 3, 2).Cells)), IntVec3.Invalid);
        if (!site.IsValid) return;
        var worker = SpawnPawn(map, site, p => !p.WorkTypeIsDisabled(WorkTypeDefOf.Doctor) &&
            !p.WorkTagIsDisabled(WorkTags.Violent), created);
        var patient = SpawnPawn(map, site + new IntVec3(-2, 0, 0), created: created);
        var loadoutWorker = SpawnPawn(map, site + new IntVec3(2, 0, 0),
            p => p.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation), created);
        loadoutWorker.inventory.innerContainer.ClearAndDestroyContents();
        Keep("ce-orders-worker", worker);
        Keep("ce-orders-patient", patient);
        Keep("ce-loadout-worker", loadoutWorker);
        var multi = AccessTools.TypeByName("CombatExtended.ExtendedLoadout.LoadoutMulti_Manager");
        if (multi != null)
        {
            var getLoadout = AccessTools.DeclaredMethod(multi, "GetLoadout", new[] { typeof(Pawn), typeof(bool) });
            getLoadout.Invoke(null, new object[] { worker, false });
            getLoadout.Invoke(null, new object[] { loadoutWorker, false });
        }

        var knife = (ThingWithComps)Make(game.Knife.def);
        worker.equipment.AddEquipment(knife);
        Inventory("ce-order-food", DefDatabase<ThingDef>.GetNamed("MealSurvivalPack"));
        Inventory("ce-order-drop", ThingDefOf.WoodLog, 3);
        Inventory("ce-order-drop-haul", ThingDefOf.Steel, 4);
        Inventory("ce-order-medicine", DefDatabase<ThingDef>.GetNamed("MedicineIndustrial"));
        Inventory("ce-order-herbal", DefDatabase<ThingDef>.GetNamed("MedicineHerbal"));

        Ground("ce-pickup-single", ThingDefOf.Gold, 1, new IntVec3(-1, 0, 2), forbidden: true);
        Ground("ce-pickup-all", DefDatabase<ThingDef>.GetNamed("Uranium"), 5, new IntVec3(0, 0, 2), forbidden: true);
        Ground("ce-pickup-count", DefDatabase<ThingDef>.GetNamed("Plasteel"), 6, new IntVec3(1, 0, 2), forbidden: true);
        Ground("ce-loadout-request", ThingDefOf.Silver, 7, new IntVec3(1, 0, 0));

        var ammoType = AccessTools.TypeByName("CombatExtended.CompAmmoUser");
        var rifleAmmo = game.Rifle.AllComps.FirstOrDefault(ammoType.IsInstanceOfType);
        if (rifleAmmo != null && AccessTools.Property(ammoType, "CurrentAmmo").GetValue(rifleAmmo) is ThingDef ammo)
            Inventory("ce-order-give-ammo", ammo, 3);

        var injury = (Hediff_Injury)HediffMaker.MakeHediff(HediffDefOf.Cut, patient, patient.RaceProps.body.corePart);
        injury.Severity = 3f;
        patient.health.AddHediff(injury);
        game.CeStabilizeInjury = injury;

        var reloadable = DefDatabase<ThingDef>.AllDefsListForReading
            .Where(def => def.IsApparel && def.GetCompProperties<CompProperties_ApparelReloadable>()?.ammoDef != null)
            .OrderBy(def => def.defName, StringComparer.Ordinal).FirstOrDefault();
        if (reloadable != null)
        {
            var props = reloadable.GetCompProperties<CompProperties_ApparelReloadable>();
            var apparel = (Apparel)Make(reloadable);
            var comp = apparel.GetComp<CompApparelReloadable>();
            var charges = AccessTools.Field(comp.GetType(), "remainingCharges");
            if (charges != null)
            {
                charges.SetValue(comp, 0);
                worker.apparel.Wear(apparel);
                Inventory("ce-order-reload-ammo", props.ammoDef,
                    Math.Max(1, Math.Max(props.ammoCountToRefill, props.ammoCountPerCharge)));
                Inventory("ce-order-reload-extra", props.ammoDef,
                    Math.Max(1, Math.Max(props.ammoCountToRefill, props.ammoCountPerCharge)));
                Keep("ce-order-reload-apparel", apparel);
            }
            else apparel.Destroy();
        }

        Thing Make(ThingDef def, int count = 1)
        {
            var thing = ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
            thing.stackCount = count;
            created.Add(thing);
            return thing;
        }

        void Inventory(string key, ThingDef def, int count = 1)
        {
            var thing = Make(def, Math.Min(count, def.stackLimit));
            if (worker.inventory.innerContainer.TryAdd(thing, canMergeWithExistingStacks: false))
                Keep(key, thing);
            else
                thing.Destroy();
        }

        void Ground(string key, ThingDef def, int count, IntVec3 offset, bool forbidden = false)
        {
            var thing = GenSpawn.Spawn(Make(def, count), site + offset, map);
            if (forbidden) thing.SetForbidden(true, warnOnFail: false);
            Keep(key, thing);
        }

        void Keep(string key, Thing thing)
        {
            game.ExtraFixtures.Add(key, thing);
            game.ExtraIds.Add(thing.thingIDNumber);
        }
    }
}
