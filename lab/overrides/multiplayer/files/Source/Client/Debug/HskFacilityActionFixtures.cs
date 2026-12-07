using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    internal static void DestroyFullFixture(Thing thing)
    {
        if (thing.Destroyed) return;
        if (thing is Building { def.defName: QuarryFixtureDef } quarry)
        {
            DestroyQuarryAssignmentFixture(quarry);
            return;
        }
        if (thing.Spawned && thing.TryGetComp<CompPsylinkable>() != null)
            thing.DeSpawn();
        if (thing.TryGetComp<CompTreeConnection>() is { } tree)
        {
            tree.ConnectedPawn?.connections?.connectedThings.Remove(thing);
            tree.connectedPawn = null;
            foreach (var dryad in tree.dryads)
                dryad.connections?.connectedThings.Remove(thing);
            tree.dryads.Clear();
        }
        if (!thing.def.destroyable)
        {
            bool allowDestroy = Thing.allowDestroyNonDestroyable;
            Thing.allowDestroyNonDestroyable = true;
            try { thing.Destroy(DestroyMode.Vanish); }
            finally { Thing.allowDestroyNonDestroyable = allowDestroy; }
            return;
        }
        if (thing is Building_FirefoamPopper popper)
            popper.autoRebuild = false;
        if (thing is not HarbingerTree || Find.Anomaly is not { } anomaly)
        {
            thing.Destroy(DestroyMode.Vanish);
            return;
        }

        // Removing a temporary tree must preserve Anomaly's next scheduled tree check.
        int nextCheck = anomaly.nextHarbingerTreeCheckTick;
        Rand.PushState();
        try
        {
            thing.Destroy(DestroyMode.Vanish);
        }
        finally
        {
            Rand.PopState();
            anomaly.nextHarbingerTreeCheckTick = nextCheck;
        }
    }

    private static void PrepareFacilityActionFixtures(HskFullGameplay game, Map map, HskFixtureFootprint<IntVec3> footprint,
        List<Thing> created, System.Action<Zone_Growing> registerZone)
    {
        AddBuilding("door", "Door");
        AddBuilding("trap", "TrapSpike");
        if (AddBuilding("popper", "FirefoamPopper") is Building_FirefoamPopper popper)
            popper.autoRebuild = false;
        AddBuilding("lamp", "StandingLamp");
        AddBuilding("shelf-a", "Shelf");
        AddBuilding("shelf-b", "Shelf");
        AddBuilding("shelf-control", "Shelf");

        var fuelDef = DefDatabase<ThingDef>.AllDefsListForReading
            .Where(def => def.BuildableByPlayer && typeof(Building).IsAssignableFrom(def.thingClass) &&
                def.GetCompProperties<CompProperties_Refuelable>() is { showAllowAutoRefuelToggle: true, fuelIsMortarBarrel: false })
            .OrderBy(def => def.GetCompProperties<CompProperties_Refuelable>().compClass == typeof(CompRefuelable) ? 0 : 1)
            .ThenBy(def => def.defName == "Campfire" ? 0 : 1).ThenBy(def => def.defName, System.StringComparer.Ordinal).FirstOrDefault();
        if (fuelDef != null)
            AddBuilding("fuel", fuelDef.defName);

        var growingCell = ReserveCell(cell => Designator_ZoneAdd.IsZoneableCell(cell, map), HskFixtureSurface.Soil);
        if (growingCell.IsValid)
        {
            var zone = new Zone_Growing(map.zoneManager);
            registerZone(zone);
            game.FacilityGrowingZone = zone;
            map.zoneManager.RegisterZone(zone);
            zone.AddCell(growingCell);
        }

        var recipe = DefDatabase<RecipeDef>.AllDefsListForReading
            .Where(def => def.unfinishedThingDef?.defName == "UnfinishedApparel" && !def.products.NullOrEmpty())
            .OrderBy(def => def.defName, System.StringComparer.Ordinal).FirstOrDefault();
        if (recipe != null && ThingDefOf.Cloth.stackLimit >= 8)
        {
            var workCell = ReserveCell(cell => cell.GetThingList(map).All(thing => !thing.def.EverHaulable));
            if (workCell.IsValid)
            {
                var unfinishedDef = recipe.unfinishedThingDef;
                var unfinished = (UnfinishedThing)ThingMaker.MakeThing(unfinishedDef,
                    unfinishedDef.MadeFromStuff && ThingDefOf.Cloth.stuffProps.CanMake(unfinishedDef)
                        ? ThingDefOf.Cloth : GenStuff.DefaultStuffFor(unfinishedDef));
                Keep("unfinished", unfinished);
                var cloth = ThingMaker.MakeThing(ThingDefOf.Cloth);
                cloth.stackCount = 8;
                Keep("ingredients", cloth);
                unfinished.recipeInt = recipe;
                unfinished.workLeft = 100f;
                unfinished.ingredients.Add(cloth);
                GenSpawn.Spawn(unfinished, workCell, map);
            }
        }

        if (ModsConfig.AnomalyActive && DefDatabase<ThingDef>.GetNamedSilentFail("Plant_TreeHarbinger") is { } treeDef)
        {
            var treeCell = ReserveCell(cell => Designator_ZoneAdd.IsZoneableCell(cell, map) &&
                GenRadial.RadialCellsAround(cell, 7f, true).Where(near => near.InBounds(map))
                    .All(near => map.zoneManager.ZoneAt(near) == null), HskFixtureSurface.Soil);
            if (treeCell.IsValid)
            {
                var tree = (HarbingerTree)ThingMaker.MakeThing(treeDef);
                tree.Growth = 1f;
                Keep("tree", tree);
                GenSpawn.Spawn(tree, treeCell, map);
            }
        }

        IntVec3 ReserveCell(System.Func<IntVec3, bool> valid, HskFixtureSurface surface = HskFixtureSurface.Concrete) => CandidateCells(map)
            .FirstOrFallback(cell => valid(cell) && footprint.TryReserve(new[] { cell }, surface), IntVec3.Invalid);

        Building AddBuilding(string key, string defName)
        {
            if (DefDatabase<ThingDef>.GetNamedSilentFail(defName) is not { } def ||
                !typeof(Building).IsAssignableFrom(def.thingClass)) return null;
            var site = FindBuildingSite(map, footprint, def);
            if (!site.Building.IsValid) return null;
            var building = SpawnBuilding(map, def, site.Building, def.CanHaveFaction ? Faction.OfPlayer : null, created);
            Track(key, building);
            return building;
        }

        void Keep(string key, Thing thing)
        {
            created.Add(thing);
            Track(key, thing);
        }

        void Track(string key, Thing thing)
        {
            game.ExtraFixtures.Add("mp-facility-" + key, thing);
            game.ExtraIds.Add(thing.thingIDNumber);
        }
    }
}
