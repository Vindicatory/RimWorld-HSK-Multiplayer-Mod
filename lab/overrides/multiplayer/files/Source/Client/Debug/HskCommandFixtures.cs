using System;
using System.Linq;
using LudeonTK;
using Multiplayer.Client.AsyncTime;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static class HskCommandFixtures
{
    [DebugAction("HSK Multiplayer Lab", "Place command test fixtures", actionType = DebugActionType.ToolMap,
        allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void Place()
    {
        if (FixtureMap is not { } map)
            return;

        var turretDef = DefDatabase<ThingDef>.GetNamedSilentFail("Turret_KPV");
        var wreckDef = DefDatabase<ThingDef>.GetNamedSilentFail("ShipWreckLanded");
        if (turretDef == null || wreckDef == null)
        {
            Log.Warning("HSK test fixtures require the KPV turret and HSK ship wreck definitions.");
            return;
        }

        var origin = UI.MouseCell();
        var turretCell = GenRadial.RadialCellsAround(origin, 12f, true)
            .FirstOrFallback(cell => Fits(turretDef, cell, map), IntVec3.Invalid);
        if (!turretCell.IsValid)
        {
            Log.Warning("HSK test fixtures need open ground near the cursor.");
            return;
        }

        var turretRect = GenAdj.OccupiedRect(turretCell, Rot4.North, turretDef.Size);
        var wreckCell = GenRadial.RadialCellsAround(origin, 12f, true)
            .FirstOrFallback(cell => Fits(wreckDef, cell, map) &&
                !GenAdj.OccupiedRect(cell, Rot4.North, wreckDef.Size).Any(turretRect.Contains), IntVec3.Invalid);
        if (!wreckCell.IsValid)
        {
            Log.Warning("HSK test fixtures need adjacent open ground for the wreck.");
            return;
        }

        var turret = SpawnBuilding(map, turretDef, turretCell, Faction.OfPlayer);
        var wreck = SpawnBuilding(map, wreckDef, wreckCell);
        Log.Message($"HSK_FIXTURE map={map.uniqueID} turret={turret.thingIDNumber} wreck={wreck.thingIDNumber}");
    }

    [DebugAction("HSK Multiplayer Lab", "Place hauling test fixture", actionType = DebugActionType.ToolMap,
        allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void PlaceHaul()
    {
        if (FixtureMap is not { } map)
            return;
        var clock = Multiplayer.GameComp.asyncTime ? (ITickable)map.AsyncTime() : Multiplayer.AsyncWorldTime;
        if (clock.DesiredTimeSpeed != TimeSpeed.Paused)
        {
            Log.Warning("Pause the map before placing the HSK hauling test fixture.");
            return;
        }
        if (map.zoneManager.AllZones.Any(zone => zone.label == HskHaulScenario.StockpileLabel))
        {
            Log.Warning("This map already has an HSK hauling test fixture. Reload the test checkpoint to repeat it.");
            return;
        }

        var destination = UI.MouseCell();
        if (!FitsHaul(map, destination))
        {
            Log.Warning("HSK hauling fixtures need a clear strip of six cells ending at the cursor.");
            return;
        }

        var itemDef = DefDatabase<ThingDef>.GetNamedSilentFail(HskHaulScenario.ItemDefName);
        if (itemDef == null || DefDatabase<WorkGiverDef>.GetNamedSilentFail("HaulToInventory") == null)
        {
            Log.Warning("HSK hauling fixtures require Pick Up And Haul and steel slag chunks.");
            return;
        }

        var (colonist, item) = SpawnHaul(map, destination, itemDef);
        Log.Message($"HSK_FIXTURE map={map.uniqueID} hauler={colonist.thingIDNumber} haul-item={item.thingIDNumber}");
    }

    internal static HskFullGameplay PrepareFull(Map map)
    {
        var turret = SpawnTestBuilding(map, "Turret_KPV", Faction.OfPlayer);
        var wreck = SpawnTestBuilding(map, "ShipWreckLanded");
        var crate = SpawnTestBuilding(map, "AncientHermeticCrate") as Building_Casket;
        var meal = ThingMaker.MakeThing(ThingDefOf.MealSurvivalPack);
        if (crate?.TryAcceptThing(meal, allowSpecialEffects: false) != true)
            throw new InvalidOperationException("Failed to stock the test crate.");

        var haulCell = FindCell(map, cell => FitsHaul(map, cell));
        var haulDef = DefDatabase<ThingDef>.GetNamed(HskHaulScenario.ItemDefName);
        var (hauler, item) = SpawnHaul(map, haulCell, haulDef);
        var operatorPawn = SpawnPawn(map, AdjacentClear(map, turret));
        var opener = SpawnPawn(map, AdjacentClear(map, crate));
        var salvager = SpawnPawn(map, AdjacentClear(map, wreck),
            pawn => !pawn.WorkTypeIsDisabled(WorkTypeDefOf.Construction));
        return new HskFullGameplay(map, turret, wreck, crate, meal, hauler, item, haulCell, operatorPawn, opener, salvager);
    }

    private static (Pawn, Thing) SpawnHaul(Map map, IntVec3 destination, ThingDef itemDef)
    {
        var itemCell = destination + HskHaulScenario.ItemOffset;
        var pawnCell = destination + HskHaulScenario.PawnOffset;
        var colonist = SpawnPawn(map, pawnCell, pawn => !pawn.WorkTypeIsDisabled(WorkTypeDefOf.Hauling));
        colonist.Name = new NameTriple("HSK", HskHaulScenario.PawnNick, "Fixture");
        colonist.workSettings.SetPriority(WorkTypeDefOf.Hauling, 3);

        var zone = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, map.zoneManager) { label = HskHaulScenario.StockpileLabel };
        zone.settings.Priority = StoragePriority.Critical;
        zone.settings.filter.SetDisallowAll();
        zone.settings.filter.SetAllow(itemDef, true);
        map.zoneManager.RegisterZone(zone);
        zone.AddCell(destination);
        var item = GenSpawn.Spawn(ThingMaker.MakeThing(itemDef), itemCell, map);
        return (colonist, item);
    }

    private static Pawn SpawnPawn(Map map, IntVec3 cell, Predicate<Pawn> validator = null)
    {
        var colonist = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer,
            forceGenerateNewPawn: true, canGeneratePawnRelations: false, allowFood: false, allowAddictions: false,
            validatorPreGear: validator, dontGiveWeapon: true));
        GenSpawn.Spawn(colonist, cell, map);
        colonist.workSettings.EnableAndInitialize();
        return colonist;
    }

    private static Building SpawnTestBuilding(Map map, string name, Faction faction = null)
    {
        var def = DefDatabase<ThingDef>.GetNamed(name);
        return SpawnBuilding(map, def, FindCell(map, cell => Fits(def, cell, map)), faction);
    }

    private static Building SpawnBuilding(Map map, ThingDef def, IntVec3 cell, Faction faction = null)
    {
        var thing = ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
        if (faction != null)
            thing.SetFaction(faction);
        return (Building)GenSpawn.Spawn(thing, cell, map, Rot4.North);
    }

    internal static IntVec3 FindCell(Map map, Predicate<IntVec3> fits)
    {
        var cell = GenRadial.RadialCellsAround(map.Center, 32f, true)
            .Concat(CellRect.WholeMap(map).Cells)
            .FirstOrFallback(cell => cell.InBounds(map) && !cell.CloseToEdge(map, 8) && fits(cell), IntVec3.Invalid);
        return cell.IsValid ? cell : throw new InvalidOperationException("No clear cell for the test fixture.");
    }

    private static IntVec3 AdjacentClear(Map map, Building building) => GenAdj.CellsAdjacentCardinal(building)
        .First(cell => Clear(cell, map));

    private static bool FitsHaul(Map map, IntVec3 destination) => Enumerable.Range(-5, 6)
        .All(x => Clear(destination + new IntVec3(x, 0, 0), map));

    private static Map FixtureMap => Multiplayer.ExecutingCmds && Multiplayer.GameComp?.debugMode == true &&
        !TickPatch.Simulating && !Multiplayer.IsReplay ? Multiplayer.MapContext : null;

    private static bool Clear(IntVec3 position, Map map) =>
        position.InBounds(map) && position.Standable(map) && !position.Fogged(map) && position.GetThingList(map).Count == 0 &&
        map.zoneManager.ZoneAt(position) == null;

    private static bool Fits(ThingDef def, IntVec3 cell, Map map) =>
        GenAdj.OccupiedRect(cell, Rot4.North, def.Size).All(position =>
            position.InBounds(map) && position.Standable(map) && !position.Fogged(map) && position.GetThingList(map).Count == 0);
}
