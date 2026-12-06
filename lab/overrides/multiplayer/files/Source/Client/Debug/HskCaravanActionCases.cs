using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private static void SetCaravanActionFixture(HskFullGameplay fixtures, Map map, SessionFixtureAction action)
    {
        if (action == SessionFixtureAction.RemoveActionCaravans)
        {
            ClearCaravanSettlement(fixtures);
            RemoveFixtureCaravans(fixtures.ActionCaravanPawns);
            fixtures.ActionCaravanPawns = null;
            fixtures.ActionCaravanWeapon = null;
            fixtures.ActionCaravanCargo = null;
            StopCaravanRoster(fixtures);
            return;
        }

        if (action == SessionFixtureAction.BeginCaravanRoster)
        {
            BeginCaravanRoster(fixtures, map);
            return;
        }

        if (action is SessionFixtureAction.CreateTradingCaravan or SessionFixtureAction.CreateRequestCaravan)
        {
            SetCaravanSettlement(fixtures, map, action);
            return;
        }

        if (fixtures.ActionCaravanPawns != null) return;
        if (action == SessionFixtureAction.CreateSupplyCaravan)
        {
            CreateCargoCaravan(fixtures, map.Tile, twoPawns: true);
            return;
        }

        bool needsGear = action == SessionFixtureAction.CreateGearCaravan;
        fixtures.ActionCaravanPawns = Enumerable.Range(0, action == SessionFixtureAction.CreateActionCaravanPair ? 2 : 1)
            .Select(_ => PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false, dontGiveWeapon: true,
                validatorPreGear: needsGear ? pawn => !pawn.WorkTagIsDisabled(WorkTags.Violent) &&
                    pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation) : null))).ToArray();

        foreach (var pawn in fixtures.ActionCaravanPawns)
            CaravanMaker.MakeCaravan(new[] { pawn }, Faction.OfPlayer, map.Tile, addToWorldPawnsIfNotAlready: true);

        if (needsGear)
        {
            var pawn = fixtures.ActionCaravanPawns[0];
            var def = fixtures.Knife.def;
            var weapon = ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
            if (pawn.inventory.innerContainer.TryAdd(weapon, canMergeWithExistingStacks: false))
                fixtures.ActionCaravanWeapon = weapon;
            else
                weapon.Destroy();
        }
    }

    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> CaravanActionCases()
        {
            yield return ("mp-caravan-move-and-pause", run => run.CaravanMoveAndPause());
            yield return ("mp-caravan-gear-transfer", run => run.CaravanGearTransfer());
            yield return ("mp-caravan-merge-selected", run => run.CaravanMergeSelected());
            foreach (var scenario in WorldCaravanCases()) yield return scenario;
        }

        private Caravan ActionCaravan => fixtures.ActionCaravanPawns?[0].GetCaravan();

        private Prepared CaravanMoveAndPause()
        {
            int destination = FindUnoccupiedNeighbor(map);
            if (destination < 0) return Prepared.Skip("no-free-passable-neighbor");

            var pause = RegisteredSetter(typeof(Caravan_PathFollower), nameof(Caravan_PathFollower.Paused));
            Step Pause(int actor, bool value) => new(players[actor], null, pause,
                () => () => ActionCaravan.pather.Paused = value,
                () => (ActionCaravan.pather.Moving && ActionCaravan.pather.Destination == destination &&
                    ActionCaravan.pather.Paused == value).ToString(), "True",
                TargetMatches: target => ReferenceEquals(target, ActionCaravan.pather));
            var order = Command(typeof(WorldSelector), "AutoOrderToTileNow");
            return PrepareCaravanAction(SessionFixtureAction.CreateActionCaravan, () => ActionCaravan?.Tile == map.Tile,
                InvokeStep(1, Find.WorldSelector, order, () => new object[] { ActionCaravan, destination },
                    () => (ActionCaravan.pather.Moving && ActionCaravan.pather.Destination == destination).ToString(), "True"),
                Pause(0, true),
                Pause(1, false));
        }

        private Prepared CaravanGearTransfer()
        {
            Pawn Pawn() => fixtures.ActionCaravanPawns[0];
            Thing Item() => fixtures.ActionCaravanWeapon;
            Step Drag(int player, string method, Func<bool> applied, bool equip)
            {
                var command = Command(typeof(WITab_Caravan_Gear), method);
                return new Step(players[player], null, command, () => () =>
                {
                    var tab = new WITab_Caravan_Gear { draggedItem = Item() };
                    WithWorldSelection(new[] { ActionCaravan }, () => command.Invoke(tab,
                        equip ? new object[] { Pawn() } : Array.Empty<object>()));
                }, () => applied().ToString(), "True", TargetMatches: target => target is WITab_Caravan_Gear);
            }

            return PrepareCaravanAction(SessionFixtureAction.CreateGearCaravan,
                () => ActionCaravan != null && Item() != null && Pawn().inventory.innerContainer.Contains(Item()),
                Drag(1, "TryEquipDraggedItem",
                    () => Pawn().equipment.Primary == Item() && !Pawn().inventory.innerContainer.Contains(Item()), equip: true),
                Drag(0, "MoveDraggedItemToInventory",
                    () => Pawn().equipment.Primary != Item() && Pawn().inventory.innerContainer.Contains(Item()), equip: false));
        }

        private Prepared CaravanMergeSelected()
        {
            Caravan[] Caravans() => fixtures.ActionCaravanPawns.Select(pawn => pawn.GetCaravan()).ToArray();
            var merge = Command(typeof(CaravanMergeUtility), nameof(CaravanMergeUtility.TryMergeSelectedCaravans));
            var step = new Step(players[1], null, merge,
                () => () => WithWorldSelection(Caravans(), () => merge.Invoke(null, null)),
                () => (ActionCaravan != null && Caravans().All(caravan => caravan == ActionCaravan) &&
                    ActionCaravan.PawnsListForReading.ToHashSet().SetEquals(fixtures.ActionCaravanPawns)).ToString(), "True",
                Details: () => $"surviving-caravan={ActionCaravan.ID}");
            return PrepareCaravanAction(SessionFixtureAction.CreateActionCaravanPair,
                () => Caravans().Distinct().Count() == 2 && Caravans().All(caravan => caravan?.Tile == map.Tile), step);
        }

        private Prepared PrepareCaravanAction(SessionFixtureAction create, Func<bool> ready, params Step[] actions)
        {
            if (HasActionCaravanFixture(fixtures)) return Prepared.Skip("existing-action-caravans");
            colonyCleanup.Add((() => HasActionCaravanFixture(fixtures),
                () => SetCaravanActionFixture(fixtures, map, SessionFixtureAction.RemoveActionCaravans)));
            var steps = new Queue<Step>();
            steps.Enqueue(SessionFixtureStep(create, () => ready().ToString(), "True"));
            foreach (var step in actions)
                steps.Enqueue(step);
            steps.Enqueue(SessionFixtureStep(SessionFixtureAction.RemoveActionCaravans,
                () => (!HasActionCaravanFixture(fixtures)).ToString(), "True"));
            return new Prepared(steps, -1);
        }

        private static void WithWorldSelection(IEnumerable<WorldObject> targets, Action action)
        {
            var selection = Find.WorldSelector;
            var original = selection.SelectedObjects.ToArray();
            int tile = selection.selectedTile;
            selection.ClearSelection();
            try
            {
                foreach (var target in targets)
                    selection.Select(target, false);
                action();
            }
            finally
            {
                selection.ClearSelection();
                foreach (var target in original)
                    selection.Select(target, false);
                selection.selectedTile = tile;
            }
        }
    }
}
