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
    private enum LaunchPadAction { BuildLauncher, LoadPod, Remove }

    internal sealed record LaunchPadFixture(Building_PodLauncher Launcher, IntVec3 Port)
    {
        internal Thing Pod { get; set; }
        internal Thing Cargo { get; set; }
        internal Pawn Passenger { get; set; }
    }

    private static Blueprint_Build PodBlueprint(Map map, IntVec3 cell) => map.thingGrid.ThingsAt(cell).OfType<Blueprint_Build>()
        .SingleOrDefault(blueprint => blueprint.def.entityDefToBuild == ThingDefOf.TransportPod);

    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void SetLaunchPadFixture(LaunchPadAction action)
    {
        if (!Multiplayer.ExecutingCmds || !HskFullQuicktest.Active || ActiveFixtures is not { } fixtures ||
            Multiplayer.MapContext is not { } map) return;
        if (action == LaunchPadAction.Remove)
        {
            ClearLaunchPadFixture(fixtures, map);
            return;
        }
        if (action == LaunchPadAction.BuildLauncher)
        {
            if (fixtures.LaunchPadTest != null) return;
            var def = DefDatabase<ThingDef>.GetNamed("PodLauncher");
            var center = fixtures.RoyalAidCell;
            var cells = GenRadial.RadialCellsAround(center, 2f, true);
            var cell = cells.FirstOrFallback(candidate =>
            {
                var port = FuelingPortUtility.GetFuelingPortCell(candidate, Rot4.North);
                return !port.Roofed(map) && port.GetZone(map) == null && !port.GetThingList(map).Any() &&
                    port.GetTerrain(map).affordances.Contains(ThingDefOf.TransportPod.terrainAffordanceNeeded) &&
                    GenConstruct.CanPlaceBlueprintAt(def, candidate, Rot4.North, map).Accepted;
            }, IntVec3.Invalid);
            if (!cell.IsValid) return;
            var launcher = (Building_PodLauncher)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
            launcher.SetFaction(Faction.OfPlayer);
            GenSpawn.Spawn(launcher, cell, map, Rot4.North);
            fixtures.LaunchPadTest = new LaunchPadFixture(launcher, FuelingPortUtility.GetFuelingPortCell(launcher));
            var fuel = launcher.GetComp<CompRefuelable>();
            fuel.Refuel(fuel.Props.fuelCapacity);
            return;
        }
        if (fixtures.LaunchPadTest is not { Pod: null } state || PodBlueprint(map, state.Port) is not { } pending) return;
        var material = pending.stuffToUse ?? GenStuff.DefaultStuffFor(ThingDefOf.TransportPod);
        pending.Destroy(DestroyMode.Cancel);
        var pod = state.Pod = ThingMaker.MakeThing(ThingDefOf.TransportPod, material);
        pod.SetFaction(Faction.OfPlayer);
        GenSpawn.Spawn(pod, state.Port, map, ThingDefOf.TransportPod.defaultPlacingRot);
        var transporter = pod.TryGetComp<CompTransporter>();
        TransporterUtility.InitiateLoading(Gen.YieldSingle(transporter));
        state.Cargo = AddFixtureStock(transporter.innerContainer, ThingDefOf.Silver, 11);
        state.Passenger = GenerateWorldFixturePawn();
        transporter.innerContainer.TryAdd(state.Passenger, canMergeWithExistingStacks: false);
    }

    internal static void ClearLaunchPadFixture(HskFullGameplay fixtures, Map map)
    {
        if (fixtures.LaunchPadTest is not { } state) return;
        PodBlueprint(map, state.Port)?.Destroy(DestroyMode.Cancel);
        if (state.Passenger is { Destroyed: false } passenger) passenger.Destroy(DestroyMode.Vanish);
        if (state.Pod is { Destroyed: false } pod) pod.Destroy(DestroyMode.Vanish);
        if (state.Cargo is { Destroyed: false } cargo) cargo.Destroy(DestroyMode.Vanish);
        foreach (var departure in map.thingGrid.ThingsAt(state.Port).OfType<FlyShipLeaving>()
            .Where(departure => departure.def == ThingDefOf.DropPodLeaving).ToArray()) departure.Destroy(DestroyMode.Vanish);
        if (!state.Launcher.Destroyed) state.Launcher.Destroy(DestroyMode.Vanish);
        fixtures.LaunchPadTest = null;
    }

    private sealed partial class Run
    {
        private Prepared BuildAndLaunchPod()
        {
            int destination = FindUnoccupiedNeighbor(map);
            if (destination < 0 || !fixtures.RoyalAidCell.IsValid || fixtures.LaunchPadTest != null ||
                DefDatabase<ThingDef>.GetNamedSilentFail("PodLauncher") is not { } launcherDef ||
                !typeof(Building_PodLauncher).IsAssignableFrom(launcherDef.thingClass) ||
                BuildCopyCommandUtility.FindAllowedDesignator(ThingDefOf.TransportPod) == null)
                return Prepared.Skip("no-pod-building-designator-or-destination");
            LaunchPadFixture State() => fixtures.LaunchPadTest;
            CompLaunchable launchable = null;
            float fuel = 0f;
            var fixture = Command(typeof(HskCommandScenarios), nameof(SetLaunchPadFixture));
            var build = RegisteredLambda(typeof(Building_PodLauncher), nameof(Building_PodLauncher.GetGizmos), 0);
            var launch = Command(typeof(CompLaunchable), nameof(CompLaunchable.TryLaunch));
            colonyCleanup.Add((() => State() != null, () => ClearLaunchPadFixture(fixtures, map)));
            var steps = new Queue<Step>();
            steps.Enqueue(InvokeStep(0, null, fixture, () => new object[] { LaunchPadAction.BuildLauncher },
                () => (State()?.Launcher.Spawned == true && PodBlueprint(map, State().Port) == null).ToString(), "True"));
            var material = GenStuff.DefaultStuffFor(ThingDefOf.TransportPod);
            Designator_Build BuildTool() => State().Launcher.GetGizmos().OfType<Designator_Build>()
                .FirstOrDefault(tool => tool.PlacingDef == ThingDefOf.TransportPod && !tool.Disabled);
            bool IsPort(object target) => target is IntVec3 cell && cell == State().Port;
            Action NativeControl()
            {
                var button = State().Launcher.GetGizmos().OfType<Command_Action>()
                    .FirstOrDefault(command => command.action?.Method == build);
                // Core SK replaces this button. Exercise the registered stock callback separately from the real HSK tool.
                return HskReplayCompatibility.NativeOrReplacedControl(button?.action, button?.Disabled == true,
                    BuildTool() != null && GenConstruct.CanPlaceBlueprintAt(ThingDefOf.TransportPod, State().Port,
                        ThingDefOf.TransportPod.defaultPlacingRot, map).Accepted, () => build.Invoke(State().Launcher, null));
            }
            steps.Enqueue(new Step(players[1], null, build, NativeControl,
                    () => (PodBlueprint(map, State().Port)?.Faction == Faction.OfPlayer).ToString(), "True",
                    TargetMatches: target => ReferenceEquals(target, State().Launcher)));
            if (HarmonyLib.AccessTools.TypeByName("SK.VanillaPatches") != null)
            {
                steps.Enqueue(new Step(players[0], null, typeof(Designator_Cancel),
                    () => () => new Designator_Cancel().DesignateSingleCell(State().Port),
                    () => (PodBlueprint(map, State().Port) == null).ToString(), "True", TargetMatches: IsPort));
                steps.Enqueue(new Step(players[1], null, typeof(Designator_Build), () => BuildTool() is { } tool ? () =>
                {
                    var previous = tool.stuffDef;
                    try
                    {
                        tool.stuffDef = material;
                        if (tool.CanDesignateCell(State().Port).Accepted) tool.DesignateSingleCell(State().Port);
                    }
                    finally { tool.stuffDef = previous; }
                } : null, () => (PodBlueprint(map, State().Port) is { } plan && plan.stuffToUse == material &&
                    plan.Faction == Faction.OfPlayer).ToString(), "True", TargetMatches: IsPort));
            }
            steps.Enqueue(InvokeStep(0, null, fixture, () => new object[] { LaunchPadAction.LoadPod }, () =>
            {
                launchable = State().Pod?.TryGetComp<CompLaunchable>();
                fuel = State().Launcher.GetComp<CompRefuelable>().Fuel;
                return (launchable is { LoadingInProgressOrReadyToLaunch: true, AllInGroupConnectedToFuelingPort: true,
                    AllFuelingPortSourcesInGroupHaveAnyFuel: true } && launchable.MaxLaunchDistance >=
                    Find.WorldGrid.TraversalDistanceBetween(map.Tile, destination) && State().Cargo != null).ToString();
            }, "True"));
            steps.Enqueue(new Step(players[1], null, launch,
                () => () => launch.Invoke(launchable, new object[] { destination, new TransportPodsArrivalAction_FormCaravan() }),
                () => (State().Pod.Destroyed && State().Launcher.GetComp<CompRefuelable>().Fuel < fuel &&
                    map.thingGrid.ThingsAt(State().Port).OfType<FlyShipLeaving>().Any(departure => departure.destinationTile == destination &&
                        departure.arrivalAction is TransportPodsArrivalAction_FormCaravan &&
                        departure.Contents.innerContainer.Contains(State().Cargo) &&
                        departure.Contents.innerContainer.Contains(State().Passenger))).ToString(),
                "True", TargetMatches: target => ReferenceEquals(target, launchable)));
            steps.Enqueue(InvokeStep(0, null, fixture, () => new object[] { LaunchPadAction.Remove },
                () => (State() == null).ToString(), "True"));
            return new Prepared(steps, -1);
        }
    }
}
