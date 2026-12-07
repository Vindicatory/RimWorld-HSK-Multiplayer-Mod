using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Multiplayer.API;
using Multiplayer.Client.Util;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareInterfaceOrderFixtures(HskFullGameplay game, Map map,
        HskFixtureFootprint<IntVec3> footprint, List<Thing> created)
    {
        if (ReserveCell() is { IsValid: true } itemCell)
        {
            var steel = ThingMaker.MakeThing(ThingDefOf.Steel);
            GenSpawn.Spawn(steel, itemCell, map);
            steel.SetForbidden(true, false);
            Keep("forbidden", steel);
        }

        if (game.ExtraFixtures.GetValueOrDefault("mp-dlc-plantable") is { } seed)
        {
            var wallCell = CandidateCells(map).Where(cell => cell.InHorDistOf(seed.Position, 24f))
                .FirstOrFallback(cell => !cell.Roofed(map) && !(cell + IntVec3.East).Roofed(map) &&
                    footprint.TryReserve(new[] { cell, cell + IntVec3.East }, HskFixtureSurface.Soil), IntVec3.Invalid);
            if (wallCell.IsValid) Keep("planting-wall", SpawnBuilding(map, ThingDefOf.Wall, wallCell, Faction.OfPlayer));
        }

        foreach (string name in new[] { "CraftingSpot", "StonecutterTable", "FueledStove" })
        {
            if (DefDatabase<ThingDef>.GetNamedSilentFail(name) is not { } def || !typeof(Building_WorkTable).IsAssignableFrom(def.thingClass) ||
                !def.AllRecipes.Any(recipe => recipe.AvailableNow && !recipe.mechanitorOnlyRecipe)) continue;
            var site = FindBuildingSite(map, footprint, def);
            if (!site.Building.IsValid) continue;
            var table = SpawnBuilding(map, def, site.Building, Faction.OfPlayer);
            Keep("worktable", table);
            break;
        }

        if (DefDatabase<PawnKindDef>.GetNamedSilentFail("Hare") is { } hare && ReserveCell() is { IsValid: true } hareCell)
        {
            var wild = PawnGenerator.GeneratePawn(new PawnGenerationRequest(hare, forceGenerateNewPawn: true));
            GenSpawn.Spawn(wild, hareCell, map);
            map.designationManager.AddDesignation(new Designation(wild, DesignationDefOf.Hunt));
            Keep("wild", wild);
        }

        if (game.ExtraFixtures.GetValueOrDefault("mp-pawn-order-soldier") is Pawn soldier &&
            DefDatabase<PawnKindDef>.GetNamedSilentFail("Husky") is { } husky && ReserveCell() is { IsValid: true } animalCell)
        {
            var animal = PawnGenerator.GeneratePawn(new PawnGenerationRequest(husky, Faction.OfPlayer,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false,
                validatorPreGear: pawn => pawn.DevelopmentalStage.Adult()));
            GenSpawn.Spawn(animal, animalCell, map);
            if (animal.training is { } training && animal.playerSettings is { } settings)
            {
                training.SetWantedRecursive(TrainableDefOf.Release, true);
                training.Train(TrainableDefOf.Obedience, soldier, complete: true);
                training.Train(TrainableDefOf.Release, soldier, complete: true);
                settings.Master = soldier;
                settings.followDrafted = true;
            }
            Keep("attack-animal", animal);
        }

        IntVec3 ReserveCell() => CandidateCells(map).FirstOrFallback(cell => footprint.TryReserve(new[] { cell }), IntVec3.Invalid);

        void Keep(string key, Thing thing)
        {
            created.Add(thing);
            game.ExtraIds.Add(thing.thingIDNumber);
            game.ExtraFixtures.Add("mp-pawn-order-interface-" + key, thing);
        }
    }
}

internal static partial class HskCommandScenarios
{
    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void RestoreBulkDesignation(Thing[] targets, bool hunt)
    {
        if (!Multiplayer.ExecutingCmds || !HskFullQuicktest.Active || Multiplayer.MapContext is not { } map) return;
        foreach (var target in targets.Where(target => target?.Map == map))
        {
            if (!hunt) target.SetForbidden(true, false);
            else if (map.designationManager.DesignationOn(target, DesignationDefOf.Hunt) == null)
                map.designationManager.AddDesignation(new Designation(target, DesignationDefOf.Hunt));
        }
    }

    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> InterfaceOrderCases()
        {
            yield return ("mp-bed-change-owner-type", run => run.ChangeBedOwnerType());
            yield return ("mp-bills-add-from-recipe-menu", run => run.AddBillFromRecipeMenu());
            yield return ("mp-release-trained-animal", run => run.ReleaseTrainedAnimal());
            yield return ("mp-designator-unforbid-all", run => run.BulkDesignation(hunt: false));
            yield return ("mp-designator-clear-hunt-orders", run => run.BulkDesignation(hunt: true));
            yield return ("mp-planting-near-building-confirmation", run => run.ConfirmPlantingNearBuilding());
        }

        private Thing InterfaceFixture(string key) => PawnOrderFixture("interface-" + key);

        private Prepared ChangeBedOwnerType()
        {
            if (PawnOrderFixture("prison-bed") is not Building_Bed { Spawned: true, ForOwnerType: BedOwnerType.Prisoner } prison ||
                PawnOrderFixture("hospital") is not Building_Bed { Spawned: true, ForOwnerType: BedOwnerType.Colonist } hospital ||
                prison.GetRoom() is not { TouchesMapEdge: false } || prison.GetRoom() == hospital.GetRoom())
                return Prepared.Skip("no-separate-prison-and-hospital-beds");
            var entry = RegisteredLambda(typeof(Building_Bed), nameof(Building_Bed.SetBedOwnerTypeByInterface), 0);
            colonyCleanup.Add((() => prison.Spawned && prison.ForOwnerType != BedOwnerType.Prisoner,
                () => prison.ForOwnerType = BedOwnerType.Prisoner));
            Step Change(int peer, BedOwnerType type) => new(players[peer], null, entry,
                () => () => UsingSelection(prison, () => prison.SetBedOwnerTypeByInterface(type)),
                () => (prison.ForOwnerType == type && hospital.ForOwnerType == BedOwnerType.Colonist && hospital.Medical).ToString(),
                "True", TargetMatches: target => target?.GetType() == entry.DeclaringType);
            return new Prepared(new Queue<Step>(new[] { Change(1, BedOwnerType.Colonist), Change(0, BedOwnerType.Prisoner) }), prison.thingIDNumber);
        }

        private Prepared AddBillFromRecipeMenu()
        {
            if (InterfaceFixture("worktable") is not Building_WorkTable { Spawned: true } table ||
                table.def.AllRecipes.FirstOrDefault(recipe => recipe.AvailableNow && recipe.AvailableOnNow(table) &&
                    !recipe.mechanitorOnlyRecipe && map.mapPawns.FreeColonists.Any(recipe.PawnSatisfiesSkillRequirements)) is not { } recipe)
                return Prepared.Skip("no-worktable-with-available-recipe");
            var entry = RegisteredLambda(typeof(ITab_Bills), "FillTab", 2);
            var optionsMaker = MpMethodUtil.GetLocalFunc(typeof(ITab_Bills), "FillTab", localFunc: "OptionsMaker");
            var previous = table.BillStack.Bills.ToHashSet();
            Bill added = null;
            colonyCleanup.Add((() => added != null && table.BillStack.Bills.Contains(added), () => table.BillStack.Delete(added)));
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[1], null, entry, () => () => UsingSelection(table, () =>
                    ((List<FloatMenuOption>)optionsMaker.Invoke(new ITab_Bills(), Array.Empty<object>())).Single(option =>
                        option.action?.Method == entry && option.Label == recipe.LabelCap).action()),
                    () => ((added = table.BillStack.Bills.SingleOrDefault(bill => !previous.Contains(bill)))?.recipe == recipe &&
                        previous.IsSubsetOf(table.BillStack.Bills)).ToString(), "True",
                    TargetMatches: target => target?.GetType() == entry.DeclaringType),
                new Step(players[0], table.BillStack, Command(typeof(BillStack), nameof(BillStack.Delete)),
                    () => () => table.BillStack.Delete(added), () => previous.SetEquals(table.BillStack.Bills).ToString(), "True"),
            }), table.thingIDNumber);
        }

        private Prepared ReleaseTrainedAnimal()
        {
            if (InterfaceFixture("attack-animal") is not Pawn { Spawned: true, playerSettings.Master: { Drafted: true } master } animal ||
                !animal.training.HasLearned(TrainableDefOf.Release) || !ThinkNode_ConditionalShouldFollowMaster.ShouldFollowMaster(animal))
                return Prepared.Skip("no-trained-animal-following-drafted-master");
            return DeviceToggle(master, master.playerSettings, "<GetGizmos>b__34_1", master.playerSettings.GetGizmos,
                () => master.playerSettings.animalsReleased);
        }

        private Prepared BulkDesignation(bool hunt)
        {
            var designator = hunt ? (Designator)DesignatorUtility.FindAllowedDesignator<Designator_Hunt>() :
                DesignatorUtility.FindAllowedDesignator<Designator_Unforbid>();
            var fixture = InterfaceFixture(hunt ? "wild" : "forbidden");
            if (designator == null || fixture is not { Spawned: true }) return Prepared.Skip("no-enabled-bulk-designator");
            var manager = map.designationManager;
            var targets = hunt ? manager.SpawnedDesignationsOfDef(DesignationDefOf.Hunt).Select(designation => designation.target.Thing).ToArray() :
                map.listerThings.AllThings.Where(thing => !thing.Fogged() && designator.CanDesignateThing(thing).Accepted).ToArray();
            if (!targets.Contains(fixture)) return Prepared.Skip("no-eligible-bulk-designation-fixture");
            bool IsMarked(Thing thing) => hunt ? manager.DesignationOn(thing, DesignationDefOf.Hunt) != null : thing.IsForbidden(Faction.OfPlayer);
            var entry = MpMethodUtil.GetLambda(typeof(Designator), nameof(Designator.RightClickFloatMenuOptions),
                parentMethodType: MethodType.Getter, lambdaOrdinal: hunt ? 1 : 0);
            RequireRegistration(entry);
            // Restore the original targets before advancing the map clock.
            colonyCleanup.Add((() => targets.Any(thing => thing.Spawned && !IsMarked(thing)), () =>
                RestoreBulkDesignation(targets, hunt)));
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[1], null, entry, () => () => designator.RightClickFloatMenuOptions.Single(option =>
                    !option.Disabled && option.action?.Method == entry).action(), () => targets.All(thing => !IsMarked(thing)).ToString(),
                    "True", TargetMatches: value => value?.GetType() == entry.DeclaringType),
                InvokeStep(0, null, Command(typeof(HskCommandScenarios), nameof(RestoreBulkDesignation)),
                    () => new object[] { targets, hunt }, () => targets.All(IsMarked).ToString(), "True"),
            }), fixture.thingIDNumber);
        }

        private Prepared ConfirmPlantingNearBuilding()
        {
            if (OrderFixture("mp-dlc-plantable") is not ThingWithComps { Spawned: true } seed ||
                seed.GetComp<CompPlantable>() is not { } comp || comp.PlantCells.Count != 0 ||
                InterfaceFixture("planting-wall") is not { Spawned: true } wall) return Prepared.Skip("no-plantable-seed-and-building");
            var cell = wall.Position + IntVec3.East;
            if (!comp.CanPlantAt(cell, map).Accepted || !comp.ConnectionStrengthReducedByNearbyBuilding(cell, out _))
                return Prepared.Skip("no-valid-planting-cell-with-building-warning");
            var entry = RegisteredLambda(typeof(CompPlantable), "BeginTargeting", 3);
            colonyCleanup.Add((() => comp.PlantCells.Contains(cell), () => comp.PlantCells.Remove(cell)));
            return new Prepared(new Queue<Step>(new[]
            {
                ConfirmOrder(1, seed, entry, () =>
                {
                    comp.BeginTargeting();
                    try { Find.Targeter.action(new LocalTargetInfo(cell)); }
                    finally { Find.Targeter.StopTargeting(); }
                }, () => comp.PlantCells.SequenceEqual(new[] { cell })),
                DeviceGizmo(0, seed, comp, "<CompGetGizmosExtra>b__8_0", comp.CompGetGizmosExtra,
                    () => comp.PlantCells.Count.ToString(), "0"),
            }), seed.thingIDNumber);
        }
    }
}
