using System;
using System.Collections.Generic;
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

    internal static HskFullGameplay PrepareFull(Map map, HskFullGameplay previous)
    {
        var turretDef = DefDatabase<ThingDef>.GetNamed("Turret_KPV");
        var wreckDef = DefDatabase<ThingDef>.GetNamed("ShipWreckLanded");
        var crateDef = DefDatabase<ThingDef>.GetNamed("AncientHermeticCrate");
        var haulDef = DefDatabase<ThingDef>.GetNamed(HskHaulScenario.ItemDefName);
        var footprint = new HskFixtureFootprint<IntVec3>(cell => Clear(cell, map));
        var turretCells = ReserveBuilding(map, footprint, turretDef);
        var crateCells = ReserveBuilding(map, footprint, crateDef);
        var wreckCells = ReserveBuilding(map, footprint, wreckDef);
        var haulCell = CandidateCells(map).FirstOrFallback(cell => footprint.TryReserve(HaulFootprint(cell)), IntVec3.Invalid);
        if (!haulCell.IsValid)
            throw new InvalidOperationException("No clear hauling lane remains after reserving the fixture work cells.");

        var created = new List<Thing>();
        Zone_Stockpile stockpile = null;
        try
        {
            var turret = SpawnBuilding(map, turretDef, turretCells.Building, Faction.OfPlayer, created);
            var wreck = SpawnBuilding(map, wreckDef, wreckCells.Building, created: created);
            var crate = (Building_Casket)SpawnBuilding(map, crateDef, crateCells.Building, created: created);
            var meal = ThingMaker.MakeThing(ThingDefOf.MealSurvivalPack);
            created.Add(meal);
            if (!crate.TryAcceptThing(meal, allowSpecialEffects: false))
                throw new InvalidOperationException("Failed to stock the test crate.");

            var (hauler, item) = SpawnHaul(map, haulCell, haulDef, created, zone => stockpile = zone);
            var operatorPawn = SpawnPawn(map, turretCells.Worker, created: created);
            var opener = SpawnPawn(map, crateCells.Worker, created: created);
            var salvager = SpawnPawn(map, wreckCells.Worker,
                pawn => !pawn.WorkTypeIsDisabled(WorkTypeDefOf.Construction), created);
            var formation = CandidateCells(map)
                .Where(cell => footprint.TryReserve(new[] { cell }))
                .Distinct().Take(2).Select(cell => SpawnPawn(map, cell, pawn => !pawn.WorkTagIsDisabled(WorkTags.Violent), created)).ToArray();
            if (formation.Length != 2)
                throw new InvalidOperationException("Two open cells are required for the defensive formation.");
            var targetDef = DefDatabase<ThingDef>.GetNamed("Wall");
            var targetCell = GenRadial.RadialCellsAround(formation[1].Position, 10f, false)
                .FirstOrFallback(cell => cell.DistanceToSquared(formation[1].Position) >= 9 &&
                    footprint.TryReserve(GenAdj.OccupiedRect(cell, Rot4.North, targetDef.Size)), IntVec3.Invalid);
            var meleeTarget = targetCell.IsValid ? SpawnBuilding(map, targetDef, targetCell, created: created) : null;
            var gate = previous == null ? CreateGateFixture(map, footprint, created) : previous.Gate?.AfterReload(map);
            return new HskFullGameplay(map, turret, wreck, crate, meal, hauler, item, haulCell, operatorPawn, opener, salvager, formation, gate, meleeTarget);
        }
        catch
        {
            stockpile?.Delete();
            foreach (var thing in Enumerable.Reverse(created).Where(thing => !thing.Destroyed))
                thing.Destroy(DestroyMode.Vanish);
            throw;
        }
    }

    private static HskGateFixture CreateGateFixture(Map map, HskFixtureFootprint<IntVec3> footprint, List<Thing> created)
    {
        var def = DefDatabase<ThingDef>.GetNamed("Stargate");
        // The stage gizmo takes every friendly pawn within three cells.
        var origin = IntVec3.Invalid;
        var passengerCell = IntVec3.Invalid;
        foreach (var cell in CandidateCells(map))
        {
            if (map.mapPawns.PawnsInFaction(Faction.OfPlayer).Any(pawn => pawn.Position.InHorDistOf(cell, 3f)))
                continue;
            var occupied = GenAdj.OccupiedRect(cell, Rot4.North, def.Size);
            passengerCell = GenRadial.RadialCellsAround(cell, 3f, false)
                .FirstOrFallback(candidate => !occupied.Contains(candidate) && footprint.TryReserve(occupied.Append(candidate)), IntVec3.Invalid);
            if (passengerCell.IsValid)
            {
                origin = cell;
                break;
            }
        }
        if (!origin.IsValid)
            return null;
        var destination = ReserveBuilding(map, footprint, def);
        var sender = SpawnBuilding(map, def, origin, Faction.OfPlayer, created);
        var receiver = SpawnBuilding(map, def, destination.Building, Faction.OfPlayer, created);
        var passenger = SpawnPawn(map, passengerCell, created: created);
        return HskGateFixture.Charged(sender, receiver, passenger);
    }

    private static (Pawn, Thing) SpawnHaul(Map map, IntVec3 destination, ThingDef itemDef,
        List<Thing> created = null, Action<Zone_Stockpile> registerZone = null)
    {
        var itemCell = destination + HskHaulScenario.ItemOffset;
        var pawnCell = destination + HskHaulScenario.PawnOffset;
        var colonist = SpawnPawn(map, pawnCell, pawn => !pawn.WorkTypeIsDisabled(WorkTypeDefOf.Hauling), created);
        colonist.Name = new NameTriple("HSK", HskHaulScenario.PawnNick, "Fixture");
        colonist.workSettings.SetPriority(WorkTypeDefOf.Hauling, 3);

        var zone = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, map.zoneManager) { label = HskHaulScenario.StockpileLabel };
        zone.settings.Priority = StoragePriority.Critical;
        zone.settings.filter.SetDisallowAll();
        zone.settings.filter.SetAllow(itemDef, true);
        map.zoneManager.RegisterZone(zone);
        registerZone?.Invoke(zone);
        zone.AddCell(destination);
        var item = ThingMaker.MakeThing(itemDef);
        created?.Add(item);
        GenSpawn.Spawn(item, itemCell, map);
        return (colonist, item);
    }

    private static Pawn SpawnPawn(Map map, IntVec3 cell, Predicate<Pawn> validator = null, List<Thing> created = null)
    {
        var colonist = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer,
            forceGenerateNewPawn: true, canGeneratePawnRelations: false, allowFood: false, allowAddictions: false,
            validatorPreGear: validator, dontGiveWeapon: true));
        created?.Add(colonist);
        GenSpawn.Spawn(colonist, cell, map);
        colonist.workSettings.EnableAndInitialize();
        return colonist;
    }

    private static Building SpawnBuilding(Map map, ThingDef def, IntVec3 cell, Faction faction = null, List<Thing> created = null)
    {
        var thing = ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
        created?.Add(thing);
        if (faction != null)
            thing.SetFaction(faction);
        return (Building)GenSpawn.Spawn(thing, cell, map, Rot4.North);
    }

    private static (IntVec3 Building, IntVec3 Worker) ReserveBuilding(Map map, HskFixtureFootprint<IntVec3> footprint, ThingDef def)
    {
        foreach (var cell in CandidateCells(map))
        {
            var occupied = GenAdj.OccupiedRect(cell, Rot4.North, def.Size).ToArray();
            var access = def.hasInteractionCell
                ? new[] { ThingUtility.InteractionCellWhenAt(def, cell, Rot4.North, map) }
                : GenAdj.CellsAdjacentCardinal(cell, Rot4.North, def.Size);
            foreach (var worker in access)
                if (!occupied.Contains(worker) && footprint.TryReserve(occupied.Append(worker)))
                    return (cell, worker);
        }
        throw new InvalidOperationException($"No clear footprint and work cell for {def.defName}.");
    }

    private static IEnumerable<IntVec3> CandidateCells(Map map) => GenRadial.RadialCellsAround(map.Center, 32f, true)
        .Concat(CellRect.WholeMap(map).Cells).Where(cell => cell.InBounds(map) && !cell.CloseToEdge(map, 8));

    private static IEnumerable<IntVec3> HaulFootprint(IntVec3 destination) =>
        Enumerable.Range(-5, 6).Select(x => destination + new IntVec3(x, 0, 0));

    private static bool FitsHaul(Map map, IntVec3 destination) => HaulFootprint(destination).All(cell => Clear(cell, map));

    private static Map FixtureMap => Multiplayer.ExecutingCmds && Multiplayer.GameComp?.debugMode == true &&
        !TickPatch.Simulating && !Multiplayer.IsReplay ? Multiplayer.MapContext : null;

    private static bool Clear(IntVec3 position, Map map) =>
        position.InBounds(map) && position.Standable(map) && !position.Fogged(map) && position.GetThingList(map).Count == 0 &&
        map.zoneManager.ZoneAt(position) == null;

    private static bool Fits(ThingDef def, IntVec3 cell, Map map) =>
        GenAdj.OccupiedRect(cell, Rot4.North, def.Size).All(position =>
            position.InBounds(map) && position.Standable(map) && !position.Fogged(map) && position.GetThingList(map).Count == 0);
}
