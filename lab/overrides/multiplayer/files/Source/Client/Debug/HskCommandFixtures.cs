using System;
using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using Multiplayer.Client.AsyncTime;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static readonly Lazy<ThingDef[]> CoreSkyfallerDefs = new(() =>
        HarmonyLib.AccessTools.TypeByName("SK.SkyfallerFlying") is { } flying
            ? DefDatabase<ThingDef>.AllDefs.Where(def => flying.IsAssignableFrom(def.thingClass)).ToArray()
            : Array.Empty<ThingDef>());

    internal static IEnumerable<Thing> CoreSkyfallers(Map map) =>
        CoreSkyfallerDefs.Value.SelectMany(def => map.listerThings.ThingsOfDef(def));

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
        var impacts = PendingImpactCells(map);
        bool Fits(ThingDef def, IntVec3 cell) => GenAdj.OccupiedRect(cell, Rot4.North, def.Size).All(position =>
            CanPrepareGround(map, impacts, position, HskFixtureSurface.Concrete, clearNaturalThings: false));
        var turretCell = GenRadial.RadialCellsAround(origin, 12f, true)
            .FirstOrFallback(cell => Fits(turretDef, cell), IntVec3.Invalid);
        if (!turretCell.IsValid)
        {
            Log.Warning("HSK test fixtures need open ground near the cursor.");
            return;
        }

        var turretRect = GenAdj.OccupiedRect(turretCell, Rot4.North, turretDef.Size);
        var wreckCell = GenRadial.RadialCellsAround(origin, 12f, true)
            .FirstOrFallback(cell => Fits(wreckDef, cell) &&
                !GenAdj.OccupiedRect(cell, Rot4.North, wreckDef.Size).Any(turretRect.Contains), IntVec3.Invalid);
        if (!wreckCell.IsValid)
        {
            Log.Warning("HSK test fixtures need adjacent open ground for the wreck.");
            return;
        }

        foreach (var cell in turretRect.Cells.Concat(GenAdj.OccupiedRect(wreckCell, Rot4.North, wreckDef.Size).Cells))
            PrepareGround(map, cell, HskFixtureSurface.Concrete);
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
        var impacts = PendingImpactCells(map);
        var cells = HaulFootprint(destination).ToArray();
        if (!cells.All(cell => CanPrepareGround(map, impacts, cell, HskFixtureSurface.Concrete, clearNaturalThings: false)))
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

        foreach (var cell in cells) PrepareGround(map, cell, HskFixtureSurface.Concrete);
        var (colonist, item) = SpawnHaul(map, destination, itemDef);
        Log.Message($"HSK_FIXTURE map={map.uniqueID} hauler={colonist.thingIDNumber} haul-item={item.thingIDNumber}");
    }

    internal static HskFullGameplay PrepareFull(Map map, HskFullGameplay previous, bool reloadedGate, Action<string> report)
    {
        // Native gizmos use IsResearchFinished on the active pack's definitions.
        var requiredBuildings = new List<ThingDef>();
        if (HskFullQuicktest.Scheduled("mp-facility-firefoam-rebuild"))
            requiredBuildings.Add(DefDatabase<ThingDef>.GetNamedSilentFail("FirefoamPopper"));
        if (HskFullQuicktest.Scheduled("mp-transport-pod-build-and-launch"))
        {
            requiredBuildings.Add(ThingDefOf.TransportPod);
            requiredBuildings.Add(DefDatabase<ThingDef>.GetNamedSilentFail("PodLauncher"));
        }
        foreach (var project in requiredBuildings.Where(def => def?.researchPrerequisites != null)
                     .SelectMany(def => def.researchPrerequisites).Distinct().OrderBy(project => project.defName, StringComparer.Ordinal))
            if (!project.IsFinished)
                Find.ResearchManager.FinishProject(project, doCompletionDialog: false, doCompletionLetter: false);

        var turretDef = DefDatabase<ThingDef>.GetNamed("Turret_KPV");
        var wreckDef = DefDatabase<ThingDef>.GetNamed("ShipWreckLanded");
        var crateDef = DefDatabase<ThingDef>.GetNamed("AncientHermeticCrate");
        var haulDef = ThingDefOf.Steel;
        var impactCells = PendingImpactCells(map);
        var groundChanges = new List<FixtureGroundChange>();
        var cleared = new List<(Thing Thing, IntVec3 Cell)>();
        var footprint = new HskFixtureFootprint<IntVec3>((cell, surface) => CanPrepareGround(map, impactCells, cell, surface,
            clearNaturalThings: true), PrepareCell);

        void PrepareCell(IntVec3 cell, HskFixtureSurface surface)
        {
            foreach (var thing in cell.GetThingList(map).OrderBy(thing => thing.thingIDNumber).ToArray())
            {
                cleared.Add((thing, cell));
                thing.DeSpawn();
            }
            PrepareGround(map, cell, surface, groundChanges);
        }

        var created = new List<Thing>();
        Zone_Stockpile stockpile = null;
        Zone_Stockpile filterStockpile = null;
        Zone_Stockpile podStockpile = null;
        Zone_Stockpile colonyStockpile = null;
        Zone_Growing facilityGrowingZone = null;
        string stage = "buildings and pawns";
        try
        {
            var firingCell = IntVec3.Invalid;
            var turretCells = FindBuildingSite(map, footprint, turretDef, CandidateCells(map)
                .Distinct().OrderByDescending(cell => cell.DistanceToSquared(map.Center) >= 625 && !cell.CloseToEdge(map, 16)),
                reserveSite: (cells, origin) => footprint.TryReserveFirstRoute(cells,
                    FiringTargets(origin, map.Center), target => GenSight.PointsOnLineOfSight(origin, target),
                    point => GenRadial.RadialCellsAround(point, 3f, true), IntVec3.Invalid, out firingCell));
            if (!turretCells.Building.IsValid)
                turretCells = ReserveBuilding(map, footprint, turretDef);
            var crateCells = ReserveBuilding(map, footprint, crateDef, dropMargin: 1);
            var wreckCells = ReserveBuilding(map, footprint, wreckDef, dropMargin: 1);
            var haulCell = CandidateCells(map).Where(cell => cell.DistanceToSquared(turretCells.Building) >= 625)
                .FirstOrFallback(cell => footprint.TryReserve(HaulShelter(cell).Cells), IntVec3.Invalid);
            if (!haulCell.IsValid)
                haulCell = CandidateCells(map).FirstOrFallback(cell => footprint.TryReserve(HaulShelter(cell).Cells), IntVec3.Invalid);
            if (!haulCell.IsValid)
                throw new InvalidOperationException("No clear hauling shelter remains after reserving the fixture work cells.");

            var turret = SpawnBuilding(map, turretDef, turretCells.Building, Faction.OfPlayer, created);
            var wreck = SpawnBuilding(map, wreckDef, wreckCells.Building, created: created);
            // Keep the wreck payload distinct from the crate meal so they cannot merge on release.
            var wreckMeal = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("MealNutrientPaste"));
            created.Add(wreckMeal);
            if (!Patches.HskLandedPodCargo.StockForSalvage(wreck, wreckMeal))
                throw new InvalidOperationException("Failed to stock the wreck's test payload.");
            var crate = (Building_Casket)SpawnBuilding(map, crateDef, crateCells.Building, created: created);
            var meal = ThingMaker.MakeThing(ThingDefOf.MealSurvivalPack);
            created.Add(meal);
            if (!crate.TryAcceptThing(meal, allowSpecialEffects: false))
                throw new InvalidOperationException("Failed to stock the test crate.");

            var targetDef = DefDatabase<ThingDef>.GetNamed("Wall");
            var haulWalls = HaulShelter(haulCell).EdgeCells
                .Select(wall => SpawnBuilding(map, targetDef, wall, Faction.OfPlayer, created)).ToArray();
            var (hauler, item) = SpawnHaul(map, haulCell, haulDef, created, zone => stockpile = zone);
            var operatorPawn = SpawnPawn(map, turretCells.Worker, pawn => !pawn.WorkTagIsDisabled(WorkTags.Violent), created);
            var opener = SpawnPawn(map, crateCells.Worker, created: created);
            var salvager = SpawnPawn(map, wreckCells.Worker,
                pawn => !pawn.WorkTypeIsDisabled(WorkTypeDefOf.Construction) &&
                    pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation), created);
            salvager.skills.GetSkill(SkillDefOf.Construction).Level = 16;
            wreck.SetForbidden(false, false);
            var formation = CandidateCells(map)
                .Where(cell => footprint.TryReserve(new[] { cell }))
                .Distinct().Take(2).Select(cell => SpawnPawn(map, cell, pawn => !pawn.WorkTagIsDisabled(WorkTags.Violent), created)).ToArray();
            if (formation.Length != 2)
                throw new InvalidOperationException("Two open cells are required for the defensive formation.");
            var targetCell = GenRadial.RadialCellsAround(formation[1].Position, 10f, false)
                .FirstOrFallback(cell => cell.DistanceToSquared(formation[1].Position) >= 9 &&
                    footprint.TryReserve(GenAdj.OccupiedRect(cell, Rot4.North, targetDef.Size)), IntVec3.Invalid);
            var meleeTarget = targetCell.IsValid ? SpawnBuilding(map, targetDef, targetCell, created: created) : null;
            stage = "stargates";
            var gate = previous == null ? CreateGateFixture(map, footprint, created) : previous.Gate?.AfterReload(map, reloadedGate);
            stage = "CE equipment and loadouts";
            var gameplay = new HskFullGameplay(map, turret, wreck, crate, meal, wreckMeal, hauler, item, haulCell,
                operatorPawn, opener, salvager, formation, gate, meleeTarget, firingCell, created);
            stage = "shared prison and choice letter fixtures";
            PrepareLetterCells(gameplay, map, footprint, created);
            var filterCell = CandidateCells(map).FirstOrFallback(cell => footprint.TryReserve(new[] { cell }), IntVec3.Invalid);
            if (filterCell.IsValid)
            {
                filterStockpile = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, map.zoneManager) { label = "HSK filter fixture" };
                map.zoneManager.RegisterZone(filterStockpile);
                filterStockpile.AddCell(filterCell);
                filterStockpile.settings.filter.SetDisallowAll();
                gameplay.FilterStockpile = filterStockpile;
            }
            gameplay.ExtraIds.AddRange(haulWalls.Select(wall => wall.thingIDNumber));
            var switchFixtures = HskCommandScenarios.FixtureTypes
                .Select(name => (Name: name, Def: SwitchFixtureDef(name), Room: HskCommandScenarios.NeedsRoom(name)))
                .ToArray();
            foreach (var (name, _, _) in switchFixtures.Where(f => f.Def == null))
                report($"type={name} missing-building-definition");
            foreach (var (name, def, room) in switchFixtures.Where(f => f.Def != null)
                .OrderByDescending(f => HskFixtureFootprint<IntVec3>.BuildingArea(f.Def.size.x, f.Def.size.z, f.Room)))
            {
                stage = name;
                var existing = gameplay.SwitchBuildings.Values.FirstOrDefault(b => b.def == def);
                if (existing != null && (!room || existing.GetRoom() is { TouchesMapEdge: false }))
                {
                    gameplay.SwitchBuildings.Add(name, existing);
                    continue;
                }
                var site = room ? (Building: CandidateCells(map).FirstOrFallback(c =>
                    footprint.TryReserve(GenAdj.OccupiedRect(c, Rot4.North, def.Size).ExpandedBy(2).Cells), IntVec3.Invalid),
                    Worker: IntVec3.Invalid) : FindBuildingSite(map, footprint, def,
                        needsPlantingSpace: HskCommandScenarios.NeedsPlantingSpace(name));
                if (!site.Building.IsValid)
                {
                    report($"type={name} no-site def={def.defName} size={def.Size} room={room}");
                    continue;
                }
                if (room)
                    foreach (var wall in GenAdj.OccupiedRect(site.Building, Rot4.North, def.Size).ExpandedBy(2).EdgeCells)
                        gameplay.ExtraIds.Add(SpawnBuilding(map, targetDef, wall, Faction.OfPlayer, created).thingIDNumber);
                gameplay.SwitchBuildings.Add(name, SpawnBuilding(map, def, site.Building, Faction.OfPlayer, created));
            }
            stage = "research, ammunition and trade fixtures";
            PrepareFinalFixtures(gameplay, map, footprint, created);
            stage = "CE optional equipment";
            PrepareCeEquipment(gameplay, map, footprint, created);
            stage = "CE inventory and order fixtures";
            PrepareCeOrders(gameplay, map, footprint, created);
            stage = "CE special weapon and armor fixtures";
            PrepareCeSpecialOrders(gameplay, map, footprint, created);
            stage = "CE mech ammunition fixtures";
            PrepareCeMechAmmo(gameplay, map, footprint, created);
            stage = "CE autoloader fixtures";
            PrepareCeAutoloader(gameplay, map, footprint, created);
            stage = "Hospitality guest and building fixtures";
            PrepareHospitality(gameplay, map, footprint, created);
            stage = "utility-mod fixtures";
            PrepareUtilityFixtures(gameplay, map, footprint, created);
            stage = "trade and transport fixtures";
            PrepareMultiplayerSessionFixtures(gameplay, map, footprint, created);
            PrepareCaravanRosterFixtures(gameplay, map, footprint, created);
            stage = "DLC command fixtures";
            PrepareMultiplayerDlcFixtures(gameplay, map, footprint, created);
            stage = "Combat Extended controls";
            PrepareMultiplayerCombatFixtures(gameplay, map, footprint, created);
            stage = "colony management fixtures";
            PrepareColonyManagementFixtures(gameplay, map, footprint, created, zone => colonyStockpile = zone);
            stage = "DLC settings fixtures";
            PrepareDlcSettingFixtures(gameplay, map, footprint, created);
            if (HskFullQuicktest.Scheduled("mp-ideo-role-assign-without-confirmation") &&
                gameplay.ExtraFixtures.GetValueOrDefault("mp-dlc-partner") is Pawn { Ideo: { } ideo } &&
                DefDatabase<PreceptDef>.GetNamedSilentFail("HSKLabNative_Role") is { } roleDef)
            {
                if (ideo.GetPrecept(roleDef) == null)
                    ideo.AddPrecept(PreceptMaker.MakePrecept(roleDef), init: true);
                ((Precept_Role)ideo.GetPrecept(roleDef)).RecacheActivity();
            }
            stage = "map action fixtures";
            PrepareMapActionFixtures(gameplay, map, footprint, created);
            stage = "cargo action fixtures";
            PrepareCargoActionFixtures(gameplay, map, footprint, created, zone => gameplay.PodStockpile = podStockpile = zone);
            stage = "device action fixtures";
            PrepareDeviceActionFixtures(gameplay, map, footprint, created);
            stage = "facility action fixtures";
            PrepareFacilityActionFixtures(gameplay, map, footprint, created, zone => facilityGrowingZone = zone);
            stage = "pawn order fixtures";
            PreparePawnOrderFixtures(gameplay, map, footprint, created);
            stage = "colony control fixtures";
            PrepareColonyControlFixtures(gameplay, map, footprint, created);
            stage = "royalty and targeted interaction fixtures";
            PrepareAdvancedActionFixtures(gameplay, map, footprint, created);
            stage = "interface and ability fixtures";
            PrepareInterfaceOrderFixtures(gameplay, map, footprint, created);
            PrepareSpecialTargetFixtures(gameplay, map, footprint, created);
            stage = "ship lifecycle fixtures";
            PrepareShipLifecycleFixtures(gameplay, map, footprint, created);
            stage = "anomaly selection fixtures";
            PrepareAnomalySelectionFixtures(gameplay, map, footprint, created);
            foreach (var (thing, _) in cleared)
                thing.Destroy(DestroyMode.Vanish);
            gameplay.GroundChanges = groundChanges;
            report($"paved={groundChanges.Count(change => change.Prepared == TerrainDefOf.Concrete)} soil={groundChanges.Count(change => change.Prepared == TerrainDefOf.SoilRich)} removed-natural-things={cleared.Count} excluded-impact-cells={impactCells.Count} firing-cell={firingCell}");
            return gameplay;
        }
        catch (Exception error)
        {
            stockpile?.Delete();
            filterStockpile?.Delete();
            podStockpile?.Delete();
            colonyStockpile?.Delete();
            facilityGrowingZone?.Delete();
            foreach (var thing in Enumerable.Reverse(created))
                DestroyFullFixture(thing);
            RestoreFixtureGround(map, groundChanges);
            foreach (var (thing, cell) in cleared.Where(pair => !pair.Thing.Destroyed))
                GenSpawn.Spawn(thing, cell, map);
            throw new InvalidOperationException($"Full fixture setup failed during {stage}.", error);
        }
    }

    private static bool CanClearForFixture(Thing thing) => thing.Faction == null && thing is Plant or Filth;

    internal record FixtureGroundChange(IntVec3 Cell, TerrainDef Original, TerrainDef Under, TerrainDef Prepared);

    private static TerrainDef FixtureTerrain(HskFixtureSurface surface) => surface switch
    {
        HskFixtureSurface.Concrete => TerrainDefOf.Concrete,
        HskFixtureSurface.Soil => TerrainDefOf.SoilRich,
        _ => null,
    };

    private static bool CanPrepareGround(Map map, HashSet<IntVec3> impacts, IntVec3 cell, HskFixtureSurface surface,
        bool clearNaturalThings, bool allowFogged = false)
    {
        if (!cell.InBounds(map) || (!allowFogged && cell.Fogged(map)) || impacts.Contains(cell) || map.zoneManager.ZoneAt(cell) != null)
            return false;
        if (surface == HskFixtureSurface.SafetyMargin)
            return cell.GetThingList(map).All(thing => CanClearForFixture(thing) ||
                thing.Faction == null && (thing.def.building?.isNaturalRock == true || thing.def.IsWithinCategory(ThingCategoryDefOf.Chunks)));
        if (cell.GetThingList(map).Any(thing => !clearNaturalThings || !CanClearForFixture(thing)))
            return false;
        if (surface == HskFixtureSurface.FiringLine) return true;

        var terrain = cell.GetTerrain(map);
        var desired = FixtureTerrain(surface);
        if (desired == null || terrain == desired) return cell.Standable(map);
        return terrain.natural && !terrain.IsWater &&
            map.designationManager.DesignationAt(cell, DesignationDefOf.SmoothFloor) == null;
    }

    private static void PrepareGround(Map map, IntVec3 cell, HskFixtureSurface surface, List<FixtureGroundChange> changes = null)
    {
        var desired = FixtureTerrain(surface);
        var original = cell.GetTerrain(map);
        if (desired == null || desired == original) return;
        changes?.Add(new FixtureGroundChange(cell, original, map.terrainGrid.UnderTerrainAt(cell), desired));
        map.terrainGrid.SetTerrain(cell, desired);
    }

    internal static void RestoreFixtureGround(Map map, IEnumerable<FixtureGroundChange> changes)
    {
        foreach (var change in changes)
        {
            if (change.Cell.GetTerrain(map) != change.Prepared) continue;
            map.terrainGrid.SetTerrain(change.Cell, change.Original);
            map.terrainGrid.SetUnderTerrain(change.Cell, change.Under);
        }
    }

    private static HashSet<IntVec3> PendingImpactCells(Map map)
    {
        return CoreSkyfallers(map).SelectMany(thing =>
        {
            var drawSize = thing.def.graphicData?.drawSize ?? UnityEngine.Vector2.one;
            float radius = HskFixtureFootprint<IntVec3>.ImpactRadius(thing.def.size.x, thing.def.size.z, drawSize.x, drawSize.y);
            return GenRadial.RadialCellsAround(thing.Position, radius, true).Where(cell => cell.InBounds(map));
        }).ToHashSet();
    }

    private static ThingDef SwitchFixtureDef(string name)
    {
        var type = HarmonyLib.AccessTools.TypeByName(name);
        if (type == null) return null;
        return DefDatabase<ThingDef>.AllDefs.Where(d => d.category == ThingCategory.Building &&
            (type != typeof(Building_Bed) || d.defName == "Bed") &&
            (type.IsAssignableFrom(d.thingClass) || d.comps?.Any(p => type.IsAssignableFrom(p.compClass)) == true) &&
            d.building != null && d.CanHaveFaction)
            .OrderBy(d => d.size.x * d.size.z).ThenBy(d => d.defName, StringComparer.Ordinal).FirstOrDefault();
    }

    private static void PrepareCeEquipment(HskFullGameplay game, Map map, HskFixtureFootprint<IntVec3> footprint, List<Thing> created)
    {
        var bipod = HarmonyLib.AccessTools.TypeByName("CombatExtended.BipodComp");
        var underBarrel = HarmonyLib.AccessTools.TypeByName("CombatExtended.CompUnderBarrel");
        var sharedMagazine = underBarrel == null ? null :
            HarmonyLib.AccessTools.Field(underBarrel.Assembly.GetType("CombatExtended.CompProperties_UnderBarrel"), "oneAmmoHolder");
        Add("ce-bipod", bipod);
        if (sharedMagazine != null)
        {
            Add("ce-underbarrel-separate", underBarrel, props => !(bool)sharedMagazine.GetValue(props));
            Add("ce-underbarrel-shared", underBarrel, props => (bool)sharedMagazine.GetValue(props));
        }

        void Add(string name, Type compType, Predicate<CompProperties> match = null)
        {
            if (compType == null) return;
            var def = DefDatabase<ThingDef>.AllDefsListForReading
                .Where(d => d.equipmentType == EquipmentType.Primary && d.IsRangedWeapon &&
                    d.comps?.Any(p => compType.IsAssignableFrom(p.compClass) && (match == null || match(p))) == true)
                .OrderBy(d => d.defName, StringComparer.Ordinal).FirstOrDefault();
            if (def == null) return;
            var cell = CandidateCells(map).FirstOrFallback(c => footprint.TryReserve(new[] { c }), IntVec3.Invalid);
            if (!cell.IsValid) return;
            var pawn = SpawnPawn(map, cell, p => !p.WorkTagIsDisabled(WorkTags.Violent), created);
            var weapon = (ThingWithComps)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
            created.Add(weapon);
            pawn.equipment.AddEquipment(weapon);
            if (compType == bipod)
                pawn.drafter.Drafted = true;
            game.ExtraFixtures.Add(name, pawn);
            game.ExtraIds.Add(pawn.thingIDNumber);
        }
    }

    private static void PrepareFinalFixtures(HskFullGameplay game, Map map, HskFixtureFootprint<IntVec3> footprint, List<Thing> created)
    {
        void Keep(string name, Thing thing)
        {
            game.ExtraFixtures.Add(name, thing);
            game.ExtraIds.Add(thing.thingIDNumber);
        }
        if (game.SwitchBuildings.TryGetValue("Rimatomics.reactorCore", out var reactor))
        {
            var site = FindBuildingSite(map, footprint, reactor.def);
            if (site.Building.IsValid) Keep("mox", SpawnBuilding(map, reactor.def, site.Building, Faction.OfPlayer, created));
        }
        if (game.SwitchBuildings.ContainsKey("Rimatomics.ReactorControl"))
        {
            var cell = CandidateCells(map).FirstOrFallback(c => footprint.TryReserve(new[] { c }), IntVec3.Invalid);
            if (cell.IsValid)
            {
                var pawn = SpawnPawn(map, cell, created: created);
                var wait = JobMaker.MakeJob(JobDefOf.Wait);
                wait.expiryInterval = 600;
                pawn.jobs.StartJob(wait, Verse.AI.JobCondition.InterruptForced);
                Keep("negotiator", pawn);
            }
        }
        var warhead = DefDatabase<ThingDef>.AllDefs.FirstOrDefault(d => d.thingClass?.FullName == "Rimatomics.Item_FissionWarhead");
        if (warhead != null)
        {
            var pos = CandidateCells(map).FirstOrFallback(c => footprint.TryReserve(new[] { c }), IntVec3.Invalid);
            if (pos.IsValid)
            {
                var item = ThingMaker.MakeThing(warhead);
                created.Add(item);
                Keep("warhead", GenSpawn.Spawn(item, pos, map));
            }
        }
        if (game.SwitchBuildings.TryGetValue("Rimatomics.Building_storagePool", out var pool) &&
            pool is IThingHolder holder && DefDatabase<ThingDef>.GetNamedSilentFail("FuelRods") is { } fuel)
        {
            var rod = ThingMaker.MakeThing(fuel);
            created.Add(rod);
            if (holder.GetDirectlyHeldThings().TryAdd(rod, false)) Keep("pool-rod", rod);
            else rod.Destroy();
        }
        if (game.SwitchBuildings.TryGetValue("Rimatomics.Building_Railgun", out var rail))
        {
            var gun = HarmonyLib.AccessTools.Field(rail.GetType(), "gun")?.GetValue(rail) as ThingWithComps;
            if (gun?.GetComp<CompChangeableProjectile>() is { } ammo && DefDatabase<ThingDef>.GetNamedSilentFail("RailgunSabot") is { } shell)
                ammo.LoadShell(shell, 1);
            // Keep a paused fire mission queued so the unpowered fixture does not immediately clear its target.
            HarmonyLib.AccessTools.Field(rail.GetType(), "burstCooldownTicksLeft").SetValue(rail, 1);
        }
        var beaconDef = DefDatabase<ThingDef>.GetNamedSilentFail("OrbitalTradeBeacon");
        if (beaconDef != null && game.SwitchBuildings.ContainsKey("Rimatomics.Building_RimatomicsResearchBench"))
        {
            var site = FindBuildingSite(map, footprint, beaconDef);
            if (site.Building.IsValid)
            {
                var beacon = SpawnBuilding(map, beaconDef, site.Building, Faction.OfPlayer, created);
                Keep("trade-beacon", beacon);
                if (beacon.GetComp<CompPowerTrader>() is { } power) power.PowerOn = true;
                foreach (var cell in GenRadial.RadialCellsAround(site.Building, 4f, false)
                    .Where(c => footprint.TryReserve(new[] { c })).Take(8))
                {
                    var silver = ThingMaker.MakeThing(ThingDefOf.Silver);
                    silver.stackCount = silver.def.stackLimit;
                    created.Add(silver);
                    game.ExtraIds.Add(GenSpawn.Spawn(silver, cell, map).thingIDNumber);
                }
            }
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
            var stagingArea = GenRadial.RadialCellsAround(cell, 3f, true).ToArray();
            passengerCell = stagingArea.FirstOrFallback(candidate => !occupied.Contains(candidate), IntVec3.Invalid);
            if (passengerCell.IsValid && footprint.TryReserve(occupied.Concat(stagingArea)))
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
        item.SetForbidden(false, false);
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

    private static (IntVec3 Building, IntVec3 Worker) ReserveBuilding(Map map, HskFixtureFootprint<IntVec3> footprint,
        ThingDef def, int dropMargin = 0)
    {
        var site = FindBuildingSite(map, footprint, def, dropMargin: dropMargin);
        if (!site.Building.IsValid)
            throw new InvalidOperationException($"No clear footprint and work cell for {def.defName}.");
        return site;
    }

    private static (IntVec3 Building, IntVec3 Worker) FindBuildingSite(Map map, HskFixtureFootprint<IntVec3> footprint,
        ThingDef def, IEnumerable<IntVec3> candidates = null, int dropMargin = 0,
        Func<IEnumerable<IntVec3>, IntVec3, bool> reserveSite = null, bool needsPlantingSpace = false)
    {
        var affordance = def.terrainAffordanceNeeded;
        var surface = affordance == null || TerrainDefOf.Concrete.affordances.Contains(affordance)
            ? HskFixtureSurface.Concrete
            : TerrainDefOf.SoilRich.affordances.Contains(affordance) ? HskFixtureSurface.Soil : HskFixtureSurface.Existing;
        foreach (var cell in candidates ?? CandidateCells(map))
        {
            var occupied = GenAdj.OccupiedRect(cell, Rot4.North, def.Size);
            if (surface == HskFixtureSurface.Existing && occupied.Cells.Any(position => !position.InBounds(map) ||
                position.GetTerrain(map).affordances?.Contains(affordance) != true))
                continue;
            var access = def.hasInteractionCell
                ? new[] { ThingUtility.InteractionCellWhenAt(def, cell, Rot4.North, map) }
                : GenAdj.CellsAdjacentCardinal(cell, Rot4.North, def.Size);
            foreach (var worker in access)
            {
                var dropCells = dropMargin == 0 ? new[] { worker } : CellRect.CenteredOn(worker, dropMargin).Cells;
                if (!HskFixtureFootprint<IntVec3>.UsableAccessCell(occupied.Contains(worker), def.hasInteractionCell,
                    def.passability != Traversability.Impassable)) continue;
                if (reserveSite != null)
                {
                    if (reserveSite(occupied.Cells.Concat(dropCells), cell)) return (cell, worker);
                    continue;
                }
                var cells = occupied.Cells.Select(position => (position, surface))
                    .Concat(dropCells.Where(position => !occupied.Contains(position))
                        .Select(position => (position, HskFixtureSurface.Concrete)));
                if (needsPlantingSpace)
                    cells = cells.Concat(occupied.ExpandedBy(1).Cells.Where(position =>
                        !occupied.Contains(position) && !dropCells.Contains(position)).Select(position => (position, HskFixtureSurface.Soil)));
                if (footprint.TryReserve(cells))
                    return (cell, worker);
            }
        }
        return (IntVec3.Invalid, IntVec3.Invalid);
    }

    private static IEnumerable<IntVec3> FiringTargets(IntVec3 origin, IntVec3 center) =>
        from length in new[] { 12, 8, 4 }
        from cell in GenAdj.AdjacentCells.Select(direction => origin + direction * length)
            .OrderByDescending(target => target.DistanceToSquared(center))
        select cell;

    private static IEnumerable<IntVec3> CandidateCells(Map map) => GenRadial.RadialCellsAround(map.Center, 32f, true)
        .Concat(CellRect.WholeMap(map).Cells).Where(cell => cell.InBounds(map) && !cell.CloseToEdge(map, 8));

    internal static IntVec3 PrepareSettlementWorkerCell(Map map)
    {
        var impacts = PendingImpactCells(map);
        var cell = CandidateCells(map).FirstOrFallback(candidate =>
            CanPrepareGround(map, impacts, candidate, HskFixtureSurface.Concrete, clearNaturalThings: false, allowFogged: true),
            IntVec3.Invalid);
        if (cell.IsValid)
        {
            PrepareGround(map, cell, HskFixtureSurface.Concrete);
            if (cell.Fogged(map)) FloodFillerFog.FloodUnfog(cell, map);
        }
        return cell;
    }

    private static IEnumerable<IntVec3> HaulFootprint(IntVec3 destination) =>
        Enumerable.Range(-5, 6).Select(x => destination + new IntVec3(x, 0, 0));

    private static CellRect HaulShelter(IntVec3 destination) =>
        new(destination.x + HskHaulScenario.ItemOffset.x - 1, destination.z - 1, 8, 3);

    private static Map FixtureMap => Multiplayer.ExecutingCmds && Multiplayer.GameComp?.debugMode == true &&
        !TickPatch.Simulating && !Multiplayer.IsReplay ? Multiplayer.MapContext : null;

    private static bool Clear(IntVec3 position, Map map) =>
        position.InBounds(map) && position.Standable(map) && !position.Fogged(map) && position.GetThingList(map).Count == 0 &&
        map.zoneManager.ZoneAt(position) == null;

}
