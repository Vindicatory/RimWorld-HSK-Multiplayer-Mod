using System;
using System.Collections.Generic;
using System.Linq;
using Multiplayer.API;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private enum ShuttleCase { Autoload, Dismiss, Send, Launch, Remove }

    internal sealed record ShuttleFixture(TransportShip Ship, Pawn Passenger, Thing Cargo, bool TemporaryPassenger);

    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void SetShuttleFixture(ShuttleCase action)
    {
        if (!Multiplayer.ExecutingCmds || !HskFullQuicktest.Active || ActiveFixtures is not { } fixtures ||
            Multiplayer.MapContext is not { } map) return;
        if (action == ShuttleCase.Remove)
        {
            ClearShuttleFixture(fixtures, map);
            return;
        }
        if (fixtures.ShuttleTest != null) return;
        var thing = ThingMaker.MakeThing(ThingDefOf.Shuttle);
        var ship = TransportShipMaker.MakeTransportShip(TransportShipDefOf.Ship_Shuttle, null, thing);
        var shuttle = ship.ShuttleComp;
        var passenger = fixtures.ExtraFixtures.GetValueOrDefault("mp-device-advanced-permit-caller") as Pawn;
        Thing cargo = null;
        shuttle.permitShuttle = action is ShuttleCase.Dismiss or ShuttleCase.Launch;
        if (action == ShuttleCase.Autoload)
        {
            shuttle.requiredPawns.Add(passenger);
        }
        else
        {
            cargo = ThingMaker.MakeThing(ThingDefOf.Steel);
            cargo.stackCount = 3;
            ship.TransporterComp.innerContainer.TryAdd(cargo, canMergeWithExistingStacks: false);
            if (action == ShuttleCase.Launch)
            {
                passenger = GenerateWorldFixturePawn();
                ship.TransporterComp.innerContainer.TryAdd(passenger, canMergeWithExistingStacks: false);
            }
        }
        fixtures.ShuttleTest = new ShuttleFixture(ship, passenger, cargo, action == ShuttleCase.Launch);
        GenSpawn.Spawn(thing, fixtures.RoyalAidCell, map);
        ship.ForceJob(ShipJobDefOf.WaitForever);
        if (action is ShuttleCase.Dismiss or ShuttleCase.Launch)
            TransporterUtility.InitiateLoading(Gen.YieldSingle(ship.TransporterComp));
    }

    internal static void ClearShuttleFixture(HskFullGameplay fixtures, Map map)
    {
        if (fixtures.ShuttleTest is not { } state) return;
        var ship = state.Ship;
        if (state.TemporaryPassenger && !state.Passenger.Destroyed) state.Passenger.Destroy(DestroyMode.Vanish);
        if (ship.ShipExistsAndIsSpawned && ship.TransporterComp.LoadingInProgressOrReadyToLaunch)
            ship.TransporterComp.CancelLoad();
        if (Find.TransportShipManager.AllTransportShips.Contains(ship)) ship.Dispose();
        if (!ship.shipThing.Destroyed) ship.shipThing.Destroy(DestroyMode.Vanish);
        if (state.Cargo is { Destroyed: false } cargo) cargo.Destroy(DestroyMode.Vanish);
        foreach (var leaving in map.thingGrid.ThingsAt(fixtures.RoyalAidCell).OfType<FlyShipLeaving>()
            .Where(faller => faller.def == ship.def.leavingSkyfaller).ToArray()) leaving.Destroy(DestroyMode.Vanish);
        fixtures.ShuttleTest = null;
    }

    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> ShuttleCommandCases()
        {
            yield return ("mp-shuttle-autoload", run => run.ShuttleActions(ShuttleCase.Autoload));
            yield return ("mp-shuttle-dismiss", run => run.ShuttleActions(ShuttleCase.Dismiss));
            yield return ("mp-shuttle-send", run => run.ShuttleActions(ShuttleCase.Send));
            yield return ("mp-shuttle-launch-to-tile", run => run.ShuttleActions(ShuttleCase.Launch));
        }

        private Prepared ShuttleActions(ShuttleCase action)
        {
            if (!ModsConfig.RoyaltyActive || !fixtures.RoyalAidCell.IsValid || fixtures.ShuttleTest != null ||
                AdvancedFixture("permit-caller") is not Pawn { Spawned: true }) return Prepared.Skip("no-shuttle-fixture-site");
            var neighbors = new List<int>();
            Find.WorldGrid.GetTileNeighbors(map.Tile, neighbors);
            int destination = neighbors.FirstOrFallback(tile => !Find.World.Impassable(tile), -1);
            if (action == ShuttleCase.Launch && destination < 0) return Prepared.Skip("no-shuttle-destination");
            var fixture = Command(typeof(HskCommandScenarios), nameof(SetShuttleFixture));
            ShuttleFixture State() => fixtures.ShuttleTest;
            FlyShipLeaving Departure() => map.thingGrid.ThingsAt(fixtures.RoyalAidCell).OfType<FlyShipLeaving>()
                .SingleOrDefault(faller => faller.def == State().Ship.def.leavingSkyfaller);
            colonyCleanup.Add((() => State() != null, () => ClearShuttleFixture(fixtures, map)));
            var steps = new Queue<Step>();
            ShipJob_Wait originalWait = null;
            steps.Enqueue(InvokeStep(0, null, fixture, () => new object[] { action },
                () => ((originalWait = State()?.Ship.curJob as ShipJob_Wait) != null && State().Ship.ShipExistsAndIsSpawned).ToString(), "True"));

            switch (action)
            {
                case ShuttleCase.Autoload:
                    var toggle = RegisteredLambda(typeof(CompShuttle), nameof(CompShuttle.CompGetGizmosExtra), 1);
                    steps.Enqueue(new Step(players[1], null, toggle, () => () => State().Ship.ShuttleComp.CompGetGizmosExtra()
                        .OfType<Command_Toggle>().Single(control => !control.Disabled && control.toggleAction?.Method == toggle).toggleAction(),
                        () => (State().Ship.ShuttleComp.Autoload && State().Ship.TransporterComp.LoadingInProgressOrReadyToLaunch &&
                            State().Ship.TransporterComp.leftToLoad?.Any(load => load.things.Contains(State().Passenger)) == true).ToString(),
                        "True", TargetMatches: target => ReferenceEquals(target, State().Ship.ShuttleComp)));
                    break;
                case ShuttleCase.Dismiss:
                case ShuttleCase.Send:
                    var button = RegisteredLambda(typeof(ShipJob_Wait), nameof(ShipJob_Wait.GetJobGizmos), action == ShuttleCase.Dismiss ? 0 : 1);
                    steps.Enqueue(new Step(players[1], null, button, () => () => originalWait.GetJobGizmos().OfType<Command_Action>()
                        .Single(control => !control.Disabled && control.action?.Method == button).action(), () => (action == ShuttleCase.Dismiss
                        ? State().Ship.curJob is ShipJob_Unload && State().Ship.shipJobs.Any(job => job.def == ShipJobDefOf.FlyAway)
                        : !State().Ship.shipThing.Spawned && Departure() is { createWorldObject: false }).ToString(),
                        "True", TargetMatches: target => ReferenceEquals(target, originalWait)));
                    break;
                case ShuttleCase.Launch:
                    var launch = Command(typeof(ShipJob_Wait), "Launch");
                    steps.Enqueue(new Step(players[1], null, launch,
                        () => () => launch.Invoke(originalWait, new object[] { destination, new TransportPodsArrivalAction_FormCaravan() }),
                        () => (!State().Ship.shipThing.Spawned && Departure() is { createWorldObject: true } leaving &&
                        leaving.destinationTile == destination && leaving.arrivalAction is TransportPodsArrivalAction_FormCaravan &&
                        State().Ship.TransporterComp.innerContainer.Count == 0 && leaving.Contents.innerContainer.Contains(State().Cargo) &&
                        leaving.Contents.innerContainer.Contains(State().Passenger)).ToString(),
                        "True", TargetMatches: target => ReferenceEquals(target, originalWait)));
                    break;
            }
            steps.Enqueue(InvokeStep(0, null, fixture, () => new object[] { ShuttleCase.Remove }, () => (State() == null).ToString(), "True"));
            return new Prepared(steps, -1);
        }
    }
}
