using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Multiplayer.Client;

public sealed class HskQuicktestMenuTarget : WorldObject
{
    internal int CaravanId = -1;
    internal int LauncherId = -1;
    internal int HolderCount;

    public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Caravan caravan)
    {
        yield return new FloatMenuOption("Select Quicktest caravan", () => CaravanId = caravan.ID);
    }

    public override IEnumerable<FloatMenuOption> GetTransportPodsFloatMenuOptions(IEnumerable<IThingHolder> pods, CompLaunchable launchable)
    {
        yield return new FloatMenuOption("Select Quicktest cargo", () =>
        {
            LauncherId = launchable.parent.thingIDNumber;
            HolderCount = pods.Count();
        });
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref CaravanId, "caravanId", -1);
        Scribe_Values.Look(ref LauncherId, "launcherId", -1);
        Scribe_Values.Look(ref HolderCount, "holderCount");
    }
}

internal static partial class HskCommandScenarios
{
    private static int FindUnoccupiedNeighbor(Map map)
    {
        var neighbors = new List<int>();
        Find.WorldGrid.GetTileNeighbors(map.Tile, neighbors);
        return neighbors.OrderBy(tile => tile).FirstOrFallback(tile =>
            Find.WorldPathGrid.Passable(tile) && !Find.WorldObjects.AnyWorldObjectAt(tile), -1);
    }

    private static void SetWorldMenuFixture(HskFullGameplay fixtures, Map map, SessionFixtureAction action)
    {
        if (action == SessionFixtureAction.OpenWorldMenuTarget)
        {
            var target = (HskQuicktestMenuTarget)WorldObjectMaker.MakeWorldObject(
                DefDatabase<WorldObjectDef>.GetNamed("HSK_QuicktestMenuTarget"));
            target.Tile = FindUnoccupiedNeighbor(map);
            if (target.Tile < 0) return;
            Find.WorldObjects.Add(target);
            fixtures.ScenarioMenuTarget = target;
        }
        else
        {
            fixtures.ScenarioMenuTarget?.Destroy();
            fixtures.ScenarioMenuTarget = null;
        }
    }

    private sealed partial class Run
    {
        private Prepared WorldMenuReplay()
        {
            if (DefDatabase<WorldObjectDef>.GetNamedSilentFail("HSK_QuicktestMenuTarget") == null ||
                FindUnoccupiedNeighbor(map) < 0 ||
                OrderFixture("mp-transport") is not ThingWithComps pod ||
                pod.GetComp<CompLaunchable>() is not { } launcher || pod.GetComp<CompTransporter>() is not { } cargo)
                return Prepared.Skip("no-menu-target-or-launchable");

            HskQuicktestMenuTarget Target() => fixtures.ScenarioMenuTarget;
            Caravan Caravan() => fixtures.SplitCaravanPawns[0].GetCaravan();
            var caravanMethod = AccessTools.DeclaredMethod(typeof(HskQuicktestMenuTarget), nameof(HskQuicktestMenuTarget.GetFloatMenuOptions));
            var podMethod = AccessTools.DeclaredMethod(typeof(HskQuicktestMenuTarget), nameof(HskQuicktestMenuTarget.GetTransportPodsFloatMenuOptions));
            var caravanHandler = Sync.handlers.OfType<SyncAction<FloatMenuOption, WorldObject, Caravan, object>>().Single();
            var podHandler = Sync.handlers.OfType<SyncAction<FloatMenuOption, WorldObject, IEnumerable<IThingHolder>, CompLaunchable>>().Single();
            return new Prepared(new Queue<Step>(new[]
            {
                SessionFixtureStep(0, SessionFixtureAction.CreateSplitCaravan, () => (Caravan() != null).ToString(), "True"),
                SessionFixtureStep(1, SessionFixtureAction.OpenWorldMenuTarget, () => (Target()?.Spawned == true).ToString(), "True"),
                new Step(players[0], null, caravanMethod, () => Target().GetFloatMenuOptions(Caravan()).Single().action,
                    () => (Target().CaravanId == Caravan().ID).ToString(), "True", ActionHandler: caravanHandler),
                new Step(players[1], null, podMethod,
                    () => Target().GetTransportPodsFloatMenuOptions(new IThingHolder[] { cargo }, launcher).Single().action,
                    () => $"{Target().LauncherId}/{Target().HolderCount}", $"{pod.thingIDNumber}/1", ActionHandler: podHandler),
                SessionFixtureStep(0, SessionFixtureAction.CloseWorldMenuTarget, () => (Target() == null).ToString(), "True"),
                SessionFixtureStep(1, SessionFixtureAction.RemoveSplitCaravans,
                    () => (fixtures.SplitCaravanPawns == null).ToString(), "True"),
            }), pod.thingIDNumber);
        }
    }
}
