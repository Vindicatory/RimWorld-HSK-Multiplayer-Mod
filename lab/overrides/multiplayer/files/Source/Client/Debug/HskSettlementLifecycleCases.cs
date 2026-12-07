using System;
using System.Collections.Generic;
using System.Linq;
using Multiplayer.Client.AsyncTime;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    internal sealed record SettlementFixture(int Tile, Pawn Pawn, Thing Cargo)
    {
        internal int OriginalParentId { get; set; } = -1;
    }

    private static int FindSettlementTile(Map home) => HskFixtureFootprint<int>.FindCampTile(home.Tile, 10, tile =>
    {
        var neighbors = new List<int>();
        Find.WorldGrid.GetTileNeighbors(tile, neighbors);
        return neighbors;
    }, tile => Find.WorldPathGrid.Passable(tile) && !Find.WorldObjects.AnyWorldObjectAt(tile) &&
        TileFinder.IsValidTileForNewSettlement(tile, null));

    private static Settlement FixtureSettlement(int tile) => Find.WorldObjects.SettlementBases
        .FirstOrDefault(settlement => settlement.Tile == tile && settlement.Faction == Faction.OfPlayer);

    private static WorldObject AbandonedFixture(int tile) => Find.WorldObjects.AllWorldObjects.FirstOrDefault(worldObject =>
        worldObject.Tile == tile && worldObject.def == WorldObjectDefOf.AbandonedSettlement && worldObject.Faction == Faction.OfPlayer);

    private static void ReturnToFixtureHome(Map home)
    {
        if (Find.CurrentMap != home) Current.Game.CurrentMap = home;
    }

    private static void SetSettlementFixture(HskFullGameplay fixtures, Map home, SessionFixtureAction action)
    {
        if (action == SessionFixtureAction.RemoveSettlementFixture)
        {
            ClearSettlementFixture(fixtures, home);
            return;
        }

        if (fixtures.SettlementTest != null) return;
        int tile = FindSettlementTile(home);
        if (tile < 0) return;
        bool abandon = action == SessionFixtureAction.CreateSettlementToAbandon;
        var pawn = abandon ? null : GenerateWorldFixturePawn();
        var state = new SettlementFixture(tile, pawn,
            pawn == null ? null : AddFixtureStock(pawn.inventory.innerContainer, ThingDefOf.Silver, 17));
        fixtures.SettlementTest = state;
        if (action == SessionFixtureAction.CreateSettlementCaravan)
        {
            CaravanMaker.MakeCaravan(new[] { pawn }, Faction.OfPlayer, tile, addToWorldPawnsIfNotAlready: true);
            return;
        }

        MapParent parent;
        if (abandon)
            parent = SettleUtility.AddNewHome(tile, Faction.OfPlayer);
        else
        {
            var encounter = (CaravansBattlefield)WorldObjectMaker.MakeWorldObject(WorldObjectDefOf.AttackedNonPlayerCaravan);
            encounter.Tile = tile;
            encounter.SetFaction(Faction.OfPlayer);
            encounter.wonBattle = true;
            Find.WorldObjects.Add(encounter);
            parent = encounter;
        }
        state.OriginalParentId = parent.ID;

        LongEventHandler.QueueLongEvent(() =>
        {
            if (!ReferenceEquals(fixtures.SettlementTest, state)) return;
            var temporaryMap = GetOrGenerateMapUtility.GetOrGenerateMap(tile, new IntVec3(100, 1, 100), null);
            if (Multiplayer.GameComp.asyncTime) temporaryMap.AsyncTime().SetDesiredTimeSpeed(TimeSpeed.Paused);
            if (pawn == null) return;
            var cell = HskCommandFixtures.PrepareSettlementWorkerCell(temporaryMap);
            if (!cell.IsValid) throw new InvalidOperationException("The settlement encounter has no clear worker cell.");
            GenSpawn.Spawn(pawn, cell, temporaryMap);
        }, "GeneratingMap", doAsynchronously: false, exceptionHandler: null);
    }

    internal static void ClearSettlementFixture(HskFullGameplay fixtures, Map home)
    {
        if (fixtures.SettlementTest is not { } state) return;
        ReturnToFixtureHome(home);
        var temporaryMap = Current.Game.FindMap(state.Tile);
        if (temporaryMap == home) throw new InvalidOperationException("The settlement fixture points to the primary map.");
        if (state.Pawn != null)
        {
            int pawnId = state.Pawn.thingIDNumber;
            var pawn = temporaryMap?.mapPawns.AllPawnsSpawned.FirstOrDefault(candidate => candidate.thingIDNumber == pawnId) ??
                Find.WorldPawns.AllPawnsAliveOrDead.FirstOrDefault(candidate => candidate.thingIDNumber == pawnId) ?? state.Pawn;
            if (pawn.Spawned && pawn.Map == temporaryMap) pawn.Destroy(DestroyMode.Vanish);
            else if (!pawn.Spawned) RemoveFixtureCaravans(new[] { pawn });
        }
        if (temporaryMap != null) Current.Game.DeinitAndRemoveMap(temporaryMap, false);
        FixtureSettlement(state.Tile)?.Destroy();
        Find.WorldObjects.AllWorldObjects.FirstOrDefault(worldObject => worldObject.ID == state.OriginalParentId)?.Destroy();
        AbandonedFixture(state.Tile)?.Destroy();
        fixtures.SettlementTest = null;
    }

    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> SettlementLifecycleCases()
        {
            yield return ("mp-settle-empty-tile", run => run.SettleFixture(existingMap: false));
            yield return ("mp-settle-existing-map", run => run.SettleFixture(existingMap: true));
            yield return ("mp-abandon-loaded-settlement", run => run.AbandonLoadedSettlement());
        }

        private bool SettlementFixtureAvailable() => fixtures.SettlementTest == null && map.IsPlayerHome &&
            !SettleUtility.PlayerSettlementsCountLimitReached && FindSettlementTile(map) >= 0;

        private Prepared SettleFixture(bool existingMap)
        {
            if (!SettlementFixtureAvailable()) return Prepared.Skip("no-secondary-settlement-site");
            var setup = existingMap ? SessionFixtureAction.CreateSettlementEncounter : SessionFixtureAction.CreateSettlementCaravan;
            var type = existingMap ? typeof(SettleInExistingMapUtility) : typeof(SettleInEmptyTileUtility);
            var method = Command(type, "Settle");
            SettlementFixture State() => fixtures.SettlementTest;
            Map encounter = null;
            MapParent originalParent = null;
            Caravan caravan = null;

            bool Ready() => State() is { } state && (existingMap ? state.Pawn.Spawned : state.Pawn.GetCaravan() != null);
            string Before()
            {
                ReturnToFixtureHome(map);
                if (!Ready()) return "fixture-unavailable";
                var state = State();
                encounter = state.Pawn.Map;
                originalParent = encounter?.Parent;
                caravan = state.Pawn.GetCaravan();
                return (state.Pawn.inventory.innerContainer.Contains(state.Cargo) &&
                    (existingMap ? originalParent is CaravansBattlefield && !encounter.IsPlayerHome &&
                        state.Pawn.Position.GetTerrain(encounter) == TerrainDefOf.Concrete :
                        caravan.Tile == state.Tile && Current.Game.FindMap(state.Tile) == null)).ToString();
            }

            string After()
            {
                ReturnToFixtureHome(map);
                var state = State();
                var settlement = FixtureSettlement(state.Tile);
                return (settlement?.Map is { IsPlayerHome: true } settled && settled != map && settled.Parent == settlement &&
                    state.Pawn.Map == settled && state.Cargo.Spawned && state.Cargo.Map == settled && state.Cargo.stackCount == 17 &&
                    (existingMap ? settled == encounter && originalParent.Destroyed : caravan.Destroyed)).ToString();
            }

            var prepare = SessionFixtureStep(setup, Before, "True") with { Ready = Ready };
            var settle = InvokeStep(1, null, method, () => new[] { existingMap ? (object)encounter : caravan }, After, "True") with
            {
                Ready = () => State()?.Pawn.Spawned == true && (existingMap || State().Pawn.GetCaravan() == null),
                Details = () => $"site={State().Tile}|map={State().Pawn.Map.uniqueID}|pawn={State().Pawn.thingIDNumber}|cargo={State().Cargo.thingIDNumber}",
            };
            return WithSettlementCleanup(prepare, settle);
        }

        private Prepared AbandonLoadedSettlement()
        {
            if (!SettlementFixtureAvailable()) return Prepared.Skip("no-secondary-settlement-site");
            var home = map.Parent;
            int mapCount = Find.Maps.Count;
            Settlement settlement = null;
            bool Ready() => fixtures.SettlementTest is { } state && FixtureSettlement(state.Tile)?.HasMap == true;
            string Before()
            {
                ReturnToFixtureHome(map);
                if (!Ready()) return "fixture-unavailable";
                settlement = FixtureSettlement(fixtures.SettlementTest.Tile);
                return (settlement != home && settlement.Map.IsPlayerHome && !settlement.Map.mapPawns.PawnsInFaction(Faction.OfPlayer).Any() &&
                    Find.Maps.Count == mapCount + 1).ToString();
            }

            int Tile() => fixtures.SettlementTest.Tile;
            var abandon = Command(typeof(SettlementAbandonUtility), "Abandon");
            var step = new Step(players[1], null, abandon,
                () => () => SettlementAbandonUtility.TryAbandonViaInterface(settlement),
                () => (settlement.Destroyed && Current.Game.FindMap(Tile()) == null && AbandonedFixture(Tile()) != null &&
                    Find.Maps.Count == mapCount && home.Map == map && map.IsPlayerHome).ToString(), "True");
            return WithSettlementCleanup(SessionFixtureStep(SessionFixtureAction.CreateSettlementToAbandon, Before, "True") with
            {
                Ready = Ready,
            }, step);
        }

        private Prepared WithSettlementCleanup(Step prepare, Step order)
        {
            int tile = -1;
            int mapCount = Find.Maps.Count;
            var readSetup = prepare.Read;
            prepare = prepare with { Read = () =>
            {
                tile = fixtures.SettlementTest?.Tile ?? -1;
                return readSetup();
            } };
            colonyCleanup.Add((() => fixtures.SettlementTest != null, () => ClearSettlementFixture(fixtures, map)));
            return new Prepared(new Queue<Step>(new[]
            {
                prepare,
                order,
                SessionFixtureStep(SessionFixtureAction.RemoveSettlementFixture, () =>
                    (tile >= 0 && fixtures.SettlementTest == null && Find.Maps.Count == mapCount && Current.Game.FindMap(tile) == null &&
                        !Find.WorldObjects.AnyWorldObjectAt(tile)).ToString(), "True"),
            }), -1);
        }
    }
}
