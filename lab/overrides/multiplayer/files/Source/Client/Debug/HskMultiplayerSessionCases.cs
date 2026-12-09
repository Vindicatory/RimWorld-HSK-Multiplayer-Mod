using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Multiplayer.API;
using Multiplayer.Client.Persistent;
using Multiplayer.Common;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareMultiplayerSessionFixtures(HskFullGameplay game, Map map,
        HskFixtureFootprint<IntVec3> footprint, List<Thing> created)
    {
        AddFixture("mp-trade", DefDatabase<ThingDef>.GetNamedSilentFail("OrbitalTradeBeacon"), ThingDefOf.Steel);
        AddFixture("mp-transport", DefDatabase<ThingDef>.GetNamedSilentFail("TransportPod"), ThingDefOf.WoodLog);
        var caravanCell = CandidateCells(map).FirstOrFallback(c => footprint.TryReserve(new[] { c }), IntVec3.Invalid);
        if (caravanCell.IsValid)
        {
            var traveler = SpawnPawn(map, caravanCell, created: created);
            game.ExtraFixtures["mp-traveler"] = traveler;
            game.ExtraIds.Add(traveler.thingIDNumber);
        }

        void AddFixture(string name, ThingDef buildingDef, ThingDef itemDef)
        {
            if (buildingDef == null) return;
            var cell = CandidateCells(map).FirstOrFallback(c =>
                footprint.TryReserve(new CellRect(c.x, c.z, 3, 3).Cells), IntVec3.Invalid);
            if (!cell.IsValid) return;
            var building = SpawnBuilding(map, buildingDef, cell + IntVec3.East + IntVec3.North, Faction.OfPlayer, created);
            if (building.GetComp<CompPowerTrader>() is { } power) power.PowerOn = true;
            var stack = ThingMaker.MakeThing(itemDef);
            stack.stackCount = 12;
            created.Add(stack);
            GenSpawn.Spawn(stack, cell + IntVec3.North, map);
            stack.SetForbidden(false, false);
            game.ExtraFixtures[name] = building;
            game.ExtraFixtures[name + "-stock"] = stack;
            game.ExtraIds.Add(building.thingIDNumber);
            game.ExtraIds.Add(stack.thingIDNumber);
        }
    }
}

internal static partial class HskCommandScenarios
{
    private enum SessionFixtureAction
    {
        OpenTrade, CloseTrade, OpenTransport, CancelTransportLoad,
        CancelCaravanDeparture, RemoveReformedCaravan, CreateSplitCaravan, RemoveSplitCaravans,
        CreateQuest, RemoveQuest, OpenNodeTree, OpenPersistentDialog, CloseDialogs, CreateWorldObjects, RemoveWorldObjects,
        ClearEmbryoBill, ClearSelfCast,
        ClearPortal, OpenRitual, AssignPsychicInvoker, ClearPsychicRitual,
        OpenWorldMenuTarget, CloseWorldMenuTarget,
        RetireCeAutoloader,
        CloseLeakedSessions,
        CreateActionCaravan, CreateActionCaravanPair, CreateGearCaravan, RemoveActionCaravans,
        ClearPawnOrderJobs,
        BeginCaravanRoster, CreateSupplyCaravan, CreateTradingCaravan, CreateRequestCaravan,
        CreateSettlementCaravan, CreateSettlementEncounter, CreateSettlementToAbandon, RemoveSettlementFixture,
        ClearAdvancedActionJobs,
        OpenRoleTestRitual,
        CreateSettlementToAttack,
        PrepareFactionCreation,
        ConfirmFactionReturn,
    }

    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void SetSessionFixture(SessionFixtureAction action)
    {
        if (!Multiplayer.ExecutingCmds || !HskFullQuicktest.Active ||
            ActiveFixtures is not { } fixtures || Multiplayer.MapContext is not { } map)
            return;

        switch (action)
        {
            case SessionFixtureAction.ConfirmFactionReturn:
                // The guest issues this barrier after the server acknowledges the return to the colony.
                break;
            case SessionFixtureAction.PrepareFactionCreation:
                // The normal faction creation wizard supplies this on the issuing peer.
                Current.Game.InitData = new GameInitData
                {
                    startingPawnCount = 0, startingAndOptionalPawns = new List<Pawn>(),
                    gameToLoad = global::Multiplayer.Client.Factions.FactionCreator.preventSpecialCalculationPathInGenTicksTicksAbs,
                };
                break;
            case SessionFixtureAction.OpenTrade:
                var stock = fixtures.ExtraFixtures["mp-trade-stock"];
                if (fixtures.ExtraFixtures["mp-trade"].TryGetComp<CompPowerTrader>() is { } beaconPower)
                    beaconPower.PowerOn = true;
                var trader = DefDatabase<TraderKindDef>.AllDefsListForReading.Where(kind =>
                    kind.orbital && kind.tradeCurrency == TradeCurrency.Silver && kind.WillTrade(stock.def))
                    .OrderBy(kind => kind.defName, StringComparer.Ordinal).First();
                fixtures.ScenarioTradeShip ??= NewTradeShip(map, trader);
                MpTradeSession.TryCreate(fixtures.ScenarioTradeShip, fixtures.Opener, false);
                break;
            case SessionFixtureAction.CloseTrade:
                CloseFixtureTrade(fixtures);
                break;
            case SessionFixtureAction.OpenTransport:
                map.MpComp().CreateTransporterLoadingSession(Faction.OfPlayer,
                    new List<CompTransporter> { ((ThingWithComps)fixtures.ExtraFixtures["mp-transport"]).GetComp<CompTransporter>() });
                break;
            case SessionFixtureAction.CancelTransportLoad:
                ((ThingWithComps)fixtures.ExtraFixtures["mp-transport"]).GetComp<CompTransporter>().CancelLoad();
                break;
            case SessionFixtureAction.CancelCaravanDeparture:
            case SessionFixtureAction.RemoveReformedCaravan:
            case SessionFixtureAction.CreateSplitCaravan:
            case SessionFixtureAction.RemoveSplitCaravans:
                SetCaravanFixture(fixtures, map, action);
                break;
            case SessionFixtureAction.CreateActionCaravan:
            case SessionFixtureAction.CreateActionCaravanPair:
            case SessionFixtureAction.CreateGearCaravan:
            case SessionFixtureAction.RemoveActionCaravans:
            case SessionFixtureAction.BeginCaravanRoster:
            case SessionFixtureAction.CreateSupplyCaravan:
            case SessionFixtureAction.CreateTradingCaravan:
            case SessionFixtureAction.CreateRequestCaravan:
                SetCaravanActionFixture(fixtures, map, action);
                break;
            case SessionFixtureAction.CreateSettlementCaravan:
            case SessionFixtureAction.CreateSettlementEncounter:
            case SessionFixtureAction.CreateSettlementToAbandon:
            case SessionFixtureAction.CreateSettlementToAttack:
            case SessionFixtureAction.RemoveSettlementFixture:
                SetSettlementFixture(fixtures, map, action);
                break;
            case SessionFixtureAction.ClearEmbryoBill:
            case SessionFixtureAction.ClearSelfCast:
                ResetDlcFixture(fixtures, action);
                break;
            case SessionFixtureAction.ClearPortal:
            case SessionFixtureAction.OpenRitual:
            case SessionFixtureAction.OpenRoleTestRitual:
            case SessionFixtureAction.AssignPsychicInvoker:
            case SessionFixtureAction.ClearPsychicRitual:
                SetRitualFixture(fixtures, map, action);
                break;
            case SessionFixtureAction.OpenWorldMenuTarget:
            case SessionFixtureAction.CloseWorldMenuTarget:
                SetWorldMenuFixture(fixtures, map, action);
                break;
            case SessionFixtureAction.RetireCeAutoloader:
                fixtures.RetireAutoloaderFixture(map);
                break;
            case SessionFixtureAction.CloseLeakedSessions:
                current.CloseLeakedSessions();
                break;
            case SessionFixtureAction.ClearPawnOrderJobs:
                foreach (var worker in current.PawnOrderWorkers())
                    HskFullGameplay.StopFixtureJob(worker);
                break;
            case SessionFixtureAction.ClearAdvancedActionJobs:
                var advancedWorker = fixtures.ExtraFixtures.GetValueOrDefault("mp-device-advanced-worker") as Pawn;
                ClearFixtureCast(advancedWorker);
                HskFullGameplay.StopFixtureJob(advancedWorker);
                if (fixtures.ExtraFixtures.GetValueOrDefault("mp-device-advanced-rocketswarm") is Building_TurretGun launcher && launcher.ForcedTarget.IsValid)
                    launcher.ResetForcedTarget();
                HskFullGameplay.StopFixtureJob(fixtures.ExtraFixtures.GetValueOrDefault("mp-device-advanced-noble") as Pawn);
                break;
            default:
                SetWorldFixture(fixtures, map, action);
                break;
        }
    }

    private static void CloseFixtureTrade(HskFullGameplay fixtures)
    {
        if (fixtures.ScenarioTradeShip is not { } ship) return;
        foreach (var trade in Multiplayer.WorldComp.trading.Where(s => s.trader == ship).ToArray())
            Multiplayer.WorldComp.RemoveTradeSession(trade);
        ship.Depart();
        fixtures.ScenarioTradeShip = null;
    }

    private static TradeShip NewTradeShip(Map map, TraderKindDef trader)
    {
        var ship = new TradeShip(trader);
        var silver = ThingMaker.MakeThing(ThingDefOf.Silver);
        silver.stackCount = 500;
        ship.GetDirectlyHeldThings().TryAdd(silver);
        map.passingShipManager.AddShip(ship);
        return ship;
    }

    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> MultiplayerSessionCases()
        {
            yield return ("mp-trade-deal-controls", run => run.TradeDealControls());
            yield return ("mp-trade-execute", run => run.TradeExecute());
            yield return ("mp-transport-loading", run => run.TransportLoading());
            yield return ("mp-caravan-departure", run => run.CaravanDeparture(false));
            yield return ("mp-caravan-reform", run => run.CaravanDeparture(true));
            yield return ("mp-caravan-split", run => run.CaravanSplit());
            foreach (var scenario in WorldCases()) yield return scenario;
            foreach (var scenario in DlcCases()) yield return scenario;
            foreach (var scenario in RitualCases()) yield return scenario;
            yield return ("mp-world-menu-replay", run => run.WorldMenuReplay());
            yield return ("mp-artillery-world-order", run => run.ArtilleryWorldOrder());
            yield return ("mp-create-secondary-faction", run => run.CreateSecondaryFaction());
        }

        private Prepared TradeDealControls() => PrepareTrade(false);
        private Prepared TradeExecute() => PrepareTrade(true);

        private Prepared PrepareTrade(bool execute)
        {
            if (OrderFixture("mp-trade-stock") is not { Spawned: true } stock ||
                !DefDatabase<TraderKindDef>.AllDefsListForReading.Any(kind =>
                    kind.orbital && kind.tradeCurrency == TradeCurrency.Silver && kind.WillTrade(stock.def)))
                return Prepared.Skip("no-orbital-trade-fixture");
            MpTradeSession Trade() => Multiplayer.WorldComp.trading.FirstOrDefault(session => session.trader == fixtures.ScenarioTradeShip);
            MpTradeSession session = null;
            Transferable Stock() => session.deal.tradeables.SingleOrDefault(item => item.thingsColony.Contains(stock));
            string Opened()
            {
                session = Trade();
                return (session != null && Stock() != null && session.playerNegotiator == fixtures.Opener).ToString();
            }
            var steps = new Queue<Step>();
            colonyCleanup.Add((() => fixtures.ScenarioTradeShip != null, () => CloseFixtureTrade(fixtures)));
            steps.Enqueue(SessionFixtureStep(SessionFixtureAction.OpenTrade, Opened, "True") with
            {
                Details = () => $"trade-session={session != null}|stock-listed={session != null && Stock() != null}|negotiator={session?.playerNegotiator == fixtures.Opener}"
            });
            steps.Enqueue(TransferSelection(1, () => session, Stock, -1));
            if (execute)
            {
                steps.Enqueue(SessionEdit(0, TradeMethod(nameof(MpTradeSession.TryExecute)), () => session,
                    () => (Trade() == null && fixtures.ScenarioTradeShip.CountHeldOf(stock.def) == 1).ToString(), "True"));
            }
            else
            {
                steps.Enqueue(SessionEdit(0, TradeMethod(nameof(MpTradeSession.Reset)), () => session,
                    () => (Stock().CountToTransfer == 0).ToString(), "True"));
                steps.Enqueue(TransferSelection(1, () => session, Stock, -1));
                steps.Enqueue(SessionEdit(0, TradeMethod(nameof(MpTradeSession.ToggleGiftMode)), () => session,
                    () => (session.giftMode && Stock().CountToTransfer == 0).ToString(), "True"));
                steps.Enqueue(InvokeStep(1, null, Command(typeof(TradingWindow), "CancelTradeSession"),
                    () => new object[] { session }, () => (Trade() == null).ToString(), "True"));
            }
            steps.Enqueue(SessionFixtureStep(SessionFixtureAction.CloseTrade, () => (fixtures.ScenarioTradeShip == null).ToString(), "True"));
            return new Prepared(steps, stock.thingIDNumber);

            System.Reflection.MethodInfo TradeMethod(string name) => Command(typeof(MpTradeSession), name);
        }

        private Prepared TransportLoading()
        {
            if (OrderFixture("mp-transport") is not ThingWithComps thing || thing.GetComp<CompTransporter>() is not { } pod ||
                OrderFixture("mp-transport-stock") is not { Spawned: true } stock)
                return Prepared.Skip("no-pod-or-cargo-fixture");
            TransporterLoading Current() => map.MpComp().sessionManager.GetFirstOfType<TransporterLoading>();
            if (Current() != null || pod.LoadingInProgressOrReadyToLaunch) return Prepared.Skip("existing-transport-load");
            TransporterLoading session = null;
            Transferable Cargo() => session.GetTransferableByThingId(stock.thingIDNumber);
            string Opened()
            {
                session = Current();
                return (session != null && session.transporters.SequenceEqual(new[] { pod }) && Cargo() != null).ToString();
            }
            string Loaded() => (Current() == null && pod.LoadingInProgressOrReadyToLaunch && pod.leftToLoad.Any(
                transfer => transfer.things.Contains(stock) && transfer.CountToTransfer == 2)).ToString();
            System.Reflection.MethodInfo TransportMethod(string name) => Command(typeof(TransporterLoading), name);
            return new Prepared(new Queue<Step>(new[]
            {
                SessionFixtureStep(SessionFixtureAction.OpenTransport, Opened, "True"),
                TransferSelection(1, () => session, Cargo, 2),
                SessionEdit(0, TransportMethod(nameof(TransporterLoading.Reset)), () => session,
                    () => (Cargo().CountToTransfer == 0).ToString(), "True"),
                SessionEdit(1, TransportMethod(nameof(TransporterLoading.Remove)), () => session,
                    () => (Current() == null && !pod.LoadingInProgressOrReadyToLaunch).ToString(), "True"),
                SessionFixtureStep(SessionFixtureAction.OpenTransport, Opened, "True"),
                TransferSelection(1, () => session, Cargo, 2),
                SessionEdit(0, TransportMethod(nameof(TransporterLoading.TryAccept)), () => session, Loaded, "True"),
                SessionFixtureStep(SessionFixtureAction.CancelTransportLoad,
                    () => (!pod.LoadingInProgressOrReadyToLaunch).ToString(), "True"),
            }), thing.thingIDNumber);
        }

        // The host owns debug fixtures. The actual player commands still run on both peers.
        private Step SessionFixtureStep(SessionFixtureAction action, Func<string> read, string expected) =>
            InvokeStep(0, null, Command(typeof(HskCommandScenarios), nameof(SetSessionFixture)),
                () => new object[] { action }, read, expected) with { FixtureAction = action.ToString() };

        private Step SessionEdit(int actor, System.Reflection.MethodInfo method, Func<object> session,
            Func<string> read, string expected, params object[] args) =>
            new(players[actor], null, method, () => () => method.Invoke(session(), args),
                read, expected, TargetMatches: target => ReferenceEquals(target, session()));

        private Step TransferSelection(int actor, Func<ISessionWithTransferables> session, Func<Transferable> item, int count)
        {
            var field = Sync.handlers.OfType<SyncField>().Single(handler => handler.targetType == typeof(MpTransferableReference) &&
                handler.memberPath.EndsWith("/CountToTransfer", StringComparison.Ordinal));
            var entry = AccessTools.Property(typeof(MpTransferableReference), nameof(MpTransferableReference.CountToTransfer));
            return new Step(players[actor], null, entry,
                () => () => field.DoSync(new MpTransferableReference(session(), item()), count),
                () => item().CountToTransfer.ToString(), count.ToString(),
                TargetMatches: target => target is MpTransferableReference reference &&
                    reference.session == session() && reference.transferable == item(), FieldHandler: field);
        }
    }
}
