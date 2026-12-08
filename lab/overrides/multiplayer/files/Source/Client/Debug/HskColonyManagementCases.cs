using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareColonyManagementFixtures(HskFullGameplay game, Map map,
        HskFixtureFootprint<IntVec3> footprint, List<Thing> created, Action<Zone_Stockpile> registerZone)
    {
        var cells = CandidateCells(map);
        if (HskFullQuicktest.Scheduled("mp-research-project-selection"))
        {
            var projects = DefDatabase<ResearchProjectDef>.AllDefsListForReading
                .Where(project => project.knowledgeCategory == null && project.baseCost > 0f).ToArray();
            if (!projects.Any(project => project.CanStartNow))
            {
                var bench = projects.Where(project => !project.IsFinished && !project.IsHidden &&
                        project.PrerequisitesCompleted && project.TechprintRequirementMet &&
                        project.PlayerMechanitorRequirementMet && project.AnalyzedThingsRequirementsMet &&
                        project.requiredResearchFacilities.NullOrEmpty() && project.requiredResearchBuilding != null)
                    .OrderBy(project => project.baseCost).ThenBy(project => project.defName, StringComparer.Ordinal)
                    .Select(project => project.requiredResearchBuilding).FirstOrDefault();
                if (bench != null) AddBuilding("mp-colony-research-bench", bench);
            }
        }
        var pawnCell = cells.FirstOrFallback(cell => footprint.TryReserve(new[] { cell }), IntVec3.Invalid);
        if (pawnCell.IsValid)
            Keep("mp-colony-pawn", SpawnPawn(map, pawnCell, pawn => pawn.RaceProps.Humanlike &&
                pawn.DevelopmentalStage.Adult() && !pawn.WorkTypeIsDisabled(WorkTypeDefOf.Hauling), created));

        if (ThingDefOf.Bed is { } bed)
            AddBuilding("mp-colony-bed", bed);
        if (DefDatabase<ThingDef>.GetNamedSilentFail("Heater") is { } heater)
            AddBuilding("mp-colony-heater", heater);
        if (DefDatabase<ThingDef>.GetNamedSilentFail("Campfire") is { } campfire)
            AddBuilding("mp-colony-gather-spot", campfire);
        if (DefDatabase<ThingDef>.GetNamedSilentFail("TableStonecutter") is { } table &&
            table.AllRecipes.FirstOrDefault(recipe => !recipe.IsSurgery && !recipe.products.NullOrEmpty()) is { } stonecutting &&
            AddBuilding("mp-colony-worktable", table) is Building_WorkTable)
            game.ColonyBills = new[] { new Bill_Production(stonecutting) { suspended = true }, new Bill_Production(stonecutting) { suspended = true } };

        var haulCell = cells.FirstOrFallback(cell => footprint.TryReserve(new[] { cell }), IntVec3.Invalid);
        if (haulCell.IsValid)
        {
            var steel = ThingMaker.MakeThing(ThingDefOf.Steel);
            created.Add(steel);
            Keep("mp-colony-designation-thing", GenSpawn.Spawn(steel, haulCell, map));
        }

        var storage = cells.FirstOrFallback(cell => footprint.TryReserve(new[] { cell }), IntVec3.Invalid);
        if (storage.IsValid)
        {
            var zone = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, map.zoneManager) { label = "HSK colony orders fixture" };
            map.zoneManager.RegisterZone(zone);
            registerZone(zone);
            zone.AddCell(storage);
            zone.settings.filter.SetDisallowAll();
            game.ColonyStockpile = zone;
        }

        if (DefDatabase<ThingDef>.GetNamedSilentFail("HandTailoringBench") is { } tailor &&
            tailor.AllRecipes.FirstOrDefault(recipe => !recipe.IsSurgery &&
                recipe.products?.Any(product => product.thingDef.IsApparel && product.thingDef.MadeFromStuff) == true) is { } apparel &&
            AddBuilding("mp-colony-bill-settings", tailor) is Building_WorkTable settingsTable)
        {
            settingsTable.BillStack.AddBill(new Bill_Production(apparel) { suspended = true });
            if (AddBuilding("mp-colony-bill-isolation", tailor) is Building_WorkTable isolationTable)
                foreach (int count in new[] { 22, 36 })
                    isolationTable.BillStack.AddBill(new Bill_Production(apparel) { suspended = true, targetCount = count });
        }

        var guestFaction = Find.FactionManager.AllFactionsVisible.Where(faction =>
                !faction.IsPlayer && !faction.defeated && faction.def.humanlikeFaction && !faction.HostileTo(Faction.OfPlayer))
            .OrderBy(faction => faction.loadID).FirstOrDefault();
        if (guestFaction != null)
        {
            AddGuest("mp-colony-prisoner", GuestStatus.Prisoner);
            if (ModsConfig.IdeologyActive) AddGuest("mp-colony-slave", GuestStatus.Slave);
        }

        Building AddBuilding(string key, ThingDef def)
        {
            var site = FindBuildingSite(map, footprint, def);
            if (!site.Building.IsValid) return null;
            var building = SpawnBuilding(map, def, site.Building, Faction.OfPlayer, created);
            Keep(key, building);
            return building;
        }

        void AddGuest(string key, GuestStatus status)
        {
            var cell = cells.FirstOrFallback(candidate => footprint.TryReserve(new[] { candidate }), IntVec3.Invalid);
            if (!cell.IsValid) return;
            var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, guestFaction,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false, allowFood: false, allowAddictions: false,
                validatorPreGear: candidate => candidate.DevelopmentalStage.Adult() && candidate.guest != null,
                dontGiveWeapon: true));
            created.Add(pawn);
            GenSpawn.Spawn(pawn, cell, map);
            pawn.guest.SetGuestStatus(Faction.OfPlayer, status);
            Keep(key, pawn);
        }

        void Keep(string key, Thing thing)
        {
            game.ExtraFixtures.Add(key, thing);
            game.ExtraIds.Add(thing.thingIDNumber);
        }
    }
}

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private Prepared AllowedAreas()
        {
            if (ColonyPawn is not { Spawned: true } pawn || pawn.playerSettings == null || !map.areaManager.CanMakeNewAllowed())
                return Prepared.Skip("no-allowed-area-fixture");
            var manager = map.areaManager;
            var initial = manager.AllAreas.ToHashSet();
            var original = pawn.playerSettings.AreaRestrictionInPawnCurrentMap;
            Area_Allowed created = null;
            colonyCleanup.Add((() => created != null && manager.AllAreas.Contains(created), () =>
            {
                if (ReferenceEquals(pawn.playerSettings.AreaRestrictionInPawnCurrentMap, created))
                    pawn.playerSettings.AreaRestrictionInPawnCurrentMap = original;
                created.Delete();
            }));
            string Created()
            {
                created = manager.AllAreas.OfType<Area_Allowed>().SingleOrDefault(area => !initial.Contains(area));
                return (created != null && created.TrueCount == 0 && manager.AllAreas.Count == initial.Count + 1).ToString();
            }

            string label = "HSK allowed area";
            var rename = RegisteredSetter(typeof(Area_Allowed), nameof(Area_Allowed.RenamableLabel));
            var invert = Command(typeof(Area), nameof(Area.Invert));
            var restriction = RegisteredSetter(typeof(Pawn_PlayerSettings), nameof(Pawn_PlayerSettings.AreaRestrictionInPawnCurrentMap));
            var delete = Command(typeof(Area), nameof(Area.Delete));
            string Assigned() => ReferenceEquals(pawn.playerSettings.AreaRestrictionInPawnCurrentMap, created).ToString();
            string Restored() => (initial.SetEquals(manager.AllAreas) &&
                ReferenceEquals(pawn.playerSettings.AreaRestrictionInPawnCurrentMap, original)).ToString();
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, manager, Command(typeof(AreaManager), nameof(AreaManager.TryMakeNewAllowed)),
                    () => new object[] { null }, Created, "True"),
                SessionEdit(0, rename, () => created, () => created.RenamableLabel, label, label),
                SessionEdit(1, invert, () => created, () => (created.TrueCount > 0 && created[pawn.Position]).ToString(), "True"),
                InvokeStep(0, pawn.playerSettings, restriction, () => new object[] { created }, Assigned, "True"),
                Set(1, pawn.playerSettings, restriction, original, () => pawn.playerSettings.AreaRestrictionInPawnCurrentMap),
                SessionEdit(0, delete, () => created, Restored, "True"),
            }), pawn.thingIDNumber);
        }

        private Prepared StockpileControls()
        {
            if (fixtures.ColonyStockpile is not { } zone)
                return Prepared.Skip("no-colony-stockpile");
            var settings = zone.GetStoreSettings();
            var queue = new Queue<Step>();
            AddReversibleSetting(queue, settings, typeof(StorageSettings), nameof(StorageSettings.Priority),
                () => settings.Priority, settings.Priority == StoragePriority.Critical ? StoragePriority.Preferred : StoragePriority.Critical);
            var source = new StorageSettings();
            source.filter.SetDisallowAll();
            source.filter.SetAllow(ThingDefOf.Steel, true);
            source.Priority = StoragePriority.Important;
            queue.Enqueue(InvokeStep(1, settings, Command(typeof(StorageSettings), nameof(StorageSettings.CopyFrom)),
                () => new object[] { source }, () => (settings.Priority == source.Priority &&
                    settings.filter.AllowedDefCount == 1 && settings.filter.Allows(ThingDefOf.Steel)).ToString(), "True"));
            queue.Enqueue(InvokeStep(0, zone, Command(typeof(Zone), nameof(Zone.Delete)),
                () => Array.Empty<object>(), () => (!map.zoneManager.AllZones.Contains(zone)).ToString(), "True"));
            return new Prepared(queue, zone.ID);
        }

        private Prepared BedControls()
        {
            if (ColonyPawn is not { Spawned: true } pawn || OrderFixture("mp-colony-bed") is not Building_Bed bed ||
                bed.GetComp<CompAssignableToPawn_Bed>() is not { } assignment || pawn.ownership.OwnedBed != null ||
                !assignment.CanAssignTo(pawn).Accepted)
                return Prepared.Skip("no-unassigned-colony-bed-and-pawn");
            var queue = new Queue<Step>();
            AddReversibleSetting(queue, bed, typeof(Building_Bed), nameof(Building_Bed.Medical), () => bed.Medical, !bed.Medical);
            var assign = Command(typeof(CompAssignableToPawn_Bed), nameof(CompAssignableToPawn_Bed.TryAssignPawn));
            var unassign = Command(typeof(CompAssignableToPawn_Bed), nameof(CompAssignableToPawn_Bed.TryUnassignPawn));
            queue.Enqueue(InvokeStep(1, assignment, assign, () => new object[] { pawn },
                () => (pawn.ownership.OwnedBed == bed && assignment.AssignedPawnsForReading.Contains(pawn)).ToString(), "True"));
            queue.Enqueue(AssignmentRemovalStep(assignment, pawn, unassign,
                () => (pawn.ownership.OwnedBed == null && !assignment.AssignedPawnsForReading.Contains(pawn)).ToString(), "True"));
            return new Prepared(queue, bed.thingIDNumber);
        }

        private Prepared ProductionBills()
        {
            if (OrderFixture("mp-colony-worktable") is not Building_WorkTable table ||
                fixtures.ColonyStockpile is not { } zone || fixtures.ColonyBills is not { Length: 2 } templates)
                return Prepared.Skip("no-production-table-and-stockpile");
            var bills = table.BillStack;
            if (bills.Count != 0) return Prepared.Skip("production-fixture-already-has-bills");

            var add = Command(typeof(BillStack), nameof(BillStack.AddBill));
            var reorder = Command(typeof(BillStack), nameof(BillStack.Reorder));
            var remove = Command(typeof(BillStack), nameof(BillStack.Delete));
            var store = Command(typeof(Bill_Production), nameof(Bill_Production.SetStoreMode));
            var include = Command(typeof(Bill_Production), nameof(Bill_Production.SetIncludeGroup));
            var group = zone.GetSlotGroup();
            Bill_Production ReadBill(int index) => bills.Bills.OfType<Bill_Production>().SingleOrDefault(bill =>
                bill.loadID == templates[index].loadID && bill.recipe == templates[index].recipe && bill.billStack == bills);
            colonyCleanup.Add((() => ReadBill(0) != null || ReadBill(1) != null, () =>
            {
                foreach (int index in new[] { 0, 1 })
                    if (ReadBill(index) is { } bill)
                        bills.Delete(bill);
            }));
            Step Add(int actor, int index) => InvokeStep(actor, bills, add, () => new object[] { templates[index] },
                () => (ReadBill(index) != null && bills.Count == index + 1).ToString(), "True");
            Step Delete(int actor, int index, int remaining) => InvokeStep(actor, bills, remove, () => new object[] { ReadBill(index) },
                () => (ReadBill(index) == null && bills.Count == remaining).ToString(), "True");

            return new Prepared(new Queue<Step>(new[]
            {
                Add(1, 0),
                Add(0, 1),
                InvokeStep(1, bills, reorder, () => new object[] { ReadBill(1), -1 },
                    () => (bills[0] == ReadBill(1) && bills[1] == ReadBill(0)).ToString(), "True"),
                SessionEdit(0, store, () => ReadBill(0), () => (ReadBill(0)?.GetStoreMode() == BillStoreModeDefOf.SpecificStockpile &&
                    ReferenceEquals(ReadBill(0).GetSlotGroup(), group)).ToString(), "True", BillStoreModeDefOf.SpecificStockpile, group),
                SessionEdit(1, include, () => ReadBill(0), () => ReferenceEquals(ReadBill(0)?.GetIncludeSlotGroup(), group).ToString(),
                    "True", group),
                Delete(0, 0, 1),
                Delete(1, 1, 0),
            }), table.thingIDNumber);
        }

        private Prepared ResearchSelection()
        {
            var research = Find.ResearchManager;
            if (research.GetProject() != null)
                return Prepared.Skip("research-project-already-selected");
            var project = DefDatabase<ResearchProjectDef>.AllDefsListForReading.Where(def =>
                    def.knowledgeCategory == null && def.baseCost > 0f && def.CanStartNow)
                .OrderBy(def => def.defName, StringComparer.Ordinal).FirstOrDefault();
            if (project == null)
                return Prepared.Skip("no-available-research-project");
            colonyCleanup.Add((() => research.GetProject() == project, () => research.StopProject(project)));
            var begin = Command(typeof(MainTabWindow_Research), "DoBeginResearch");
            var stop = Command(typeof(ResearchManager), nameof(ResearchManager.StopProject));
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, new MainTabWindow_Research(), begin, () => new object[] { project },
                    () => (research.GetProject() == project).ToString(), "True") with { TargetMatches = target => target is MainTabWindow_Research },
                InvokeStep(0, research, stop, () => new object[] { project },
                    () => (research.GetProject() == null).ToString(), "True"),
            }), -1);
        }

        private Prepared ColonyDesignation()
        {
            if (OrderFixture("mp-colony-designation-thing") is not { Spawned: true } thing)
                return Prepared.Skip("no-designation-target");
            var manager = map.designationManager;
            Designation Current() => manager.DesignationOn(thing, DesignationDefOf.Haul);
            if (Current() != null) return Prepared.Skip("fixture-already-marked-for-haul");
            colonyCleanup.Add((() => Current() != null, () => manager.RemoveDesignation(Current())));
            var add = Command(typeof(DesignationManager), nameof(DesignationManager.AddDesignation));
            var remove = Command(typeof(DesignationManager), nameof(DesignationManager.RemoveDesignation));
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, manager, add, () => new object[] { new Designation(thing, DesignationDefOf.Haul) },
                    () => (Current()?.target.Thing == thing).ToString(), "True"),
                InvokeStep(0, manager, remove, () => new object[] { Current() },
                    () => (Current() == null).ToString(), "True"),
            }), thing.thingIDNumber);
        }

        private Prepared HeaterControls()
        {
            if (OrderFixture("mp-colony-heater")?.TryGetComp<CompTempControl>() is not { } heater)
                return Prepared.Skip("no-colony-heater");
            var change = Command(typeof(CompTempControl), "InterfaceChangeTargetTemperature_NewTemp");
            var reset = Command(typeof(CompTempControl), "<CompGetGizmosExtra>b__12_2");
            const float defaultTemperature = 21f;
            float initial = heater.TargetTemperature;
            const float testTemperature = 36f;
            float target = initial == testTemperature ? 31f : testTemperature;
            bool At(float expected) => Math.Abs(heater.TargetTemperature - expected) < 0.001f;
            var steps = new Queue<Step>();
            steps.Enqueue(InvokeStep(1, heater, change, () => new object[] { target - initial }, () => At(target).ToString(), "True"));
            steps.Enqueue(new Step(players[0], heater, reset,
                () => heater.CompGetGizmosExtra().OfType<Command_Action>()
                    .SingleOrDefault(command => !command.Disabled && command.action?.Method == reset)?.action,
                () => At(defaultTemperature).ToString(), "True"));
            if (initial != defaultTemperature)
                steps.Enqueue(InvokeStep(1, heater, change, () => new object[] { initial - defaultTemperature },
                    () => At(initial).ToString(), "True"));
            return new Prepared(steps, heater.parent.thingIDNumber);
        }

        private Prepared GatheringSpot()
        {
            if (OrderFixture("mp-colony-gather-spot")?.TryGetComp<CompGatherSpot>() is not { } spot)
                return Prepared.Skip("no-colony-gathering-spot");
            var queue = new Queue<Step>();
            AddReversibleSetting(queue, spot, typeof(CompGatherSpot), nameof(CompGatherSpot.Active), () => spot.Active, !spot.Active);
            return new Prepared(queue, spot.parent.thingIDNumber);
        }
    }
}
