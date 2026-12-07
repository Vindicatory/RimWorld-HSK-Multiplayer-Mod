using System;
using System.Collections.Generic;
using System.Linq;
using Multiplayer.Client.Util;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareCaravanRosterFixtures(HskFullGameplay game, Map map,
        HskFixtureFootprint<IntVec3> footprint, List<Thing> created)
    {
        var cells = CandidateCells(map).Where(cell => footprint.TryReserve(new[] { cell })).Take(2).ToArray();
        if (cells.Length < 2) return;
        for (int i = 0; i < cells.Length; i++)
        {
            var pawn = SpawnPawn(map, cells[i], created: created);
            game.ExtraFixtures[$"mp-caravan-roster-{i}"] = pawn;
            game.ExtraIds.Add(pawn.thingIDNumber);
        }
    }
}

internal static partial class HskCommandScenarios
{
    private static Pawn CaravanRosterPawn(HskFullGameplay fixtures, int index) =>
        fixtures.ExtraFixtures.GetValueOrDefault($"mp-caravan-roster-{index}") as Pawn;

    private static Lord CaravanRoster(HskFullGameplay fixtures) =>
        CaravanRosterPawn(fixtures, 0)?.GetLord() is { LordJob: LordJob_FormAndSendCaravan } lord ? lord : null;

    private static bool HasActionCaravanFixture(HskFullGameplay fixtures) => fixtures.ActionCaravanPawns != null ||
        fixtures.ActionCaravanSettlement != null || CaravanRoster(fixtures) != null;

    private static void BeginCaravanRoster(HskFullGameplay fixtures, Map map)
    {
        var first = CaravanRosterPawn(fixtures, 0);
        int destination = FindUnoccupiedNeighbor(map);
        if (first is not { Spawned: true, Downed: false } || first.GetLord() != null || destination < 0) return;
        var exit = CellRect.WholeMap(map).EdgeCells.FirstOrFallback(cell => cell.Standable(map) &&
            first.CanReach(cell, PathEndMode.OnCell, Danger.Deadly), IntVec3.Invalid);
        if (exit.IsValid)
            CaravanFormingUtility.StartFormingCaravan(new List<Pawn> { first }, new List<Pawn>(), Faction.OfPlayer,
                new List<TransferableOneWay>(), first.Position, exit, map.Tile, destination);
    }

    private static void StopCaravanRoster(HskFullGameplay fixtures)
    {
        if (CaravanRoster(fixtures) is { } lord) CaravanFormingUtility.StopFormingCaravan(lord);
    }

    private static void CreateCargoCaravan(HskFullGameplay fixtures, int tile, bool twoPawns)
    {
        var pawns = Enumerable.Range(0, twoPawns ? 2 : 1).Select(_ => PawnGenerator.GeneratePawn(
            new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true,
                canGeneratePawnRelations: false, dontGiveWeapon: true, allowFood: false, developmentalStages: DevelopmentalStage.Adult,
                validatorPreGear: pawn => !pawn.WorkTagIsDisabled(WorkTags.Social) && !pawn.Downed))).ToArray();
        fixtures.ActionCaravanPawns = pawns;
        CaravanMaker.MakeCaravan(pawns, Faction.OfPlayer, tile, addToWorldPawnsIfNotAlready: true);
        fixtures.ActionCaravanCargo = new[]
        {
            AddFixtureStock(pawns[0].inventory.innerContainer, ThingDefOf.Steel, 3),
            AddFixtureStock(pawns[pawns.Length - 1].inventory.innerContainer, ThingDefOf.Steel, 5),
            AddFixtureStock(pawns[0].inventory.innerContainer, ThingDefOf.Silver, 11),
        };
    }

    private static Thing AddFixtureStock(ThingOwner owner, ThingDef def, int count)
    {
        var item = ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
        item.stackCount = count;
        if (owner.TryAdd(item, canMergeWithExistingStacks: false)) return item;
        item.Destroy();
        throw new InvalidOperationException($"Could not add Quicktest stock {def.defName}.");
    }

    private static Faction CaravanTradeFaction() => Find.FactionManager.AllFactionsVisible
        .FirstOrDefault(faction => faction != Faction.OfPlayer && !faction.defeated && !faction.HostileTo(Faction.OfPlayer) &&
            !faction.def.baseTraderKinds.NullOrEmpty() && faction.def.baseTraderKinds.All(kind =>
                kind.permitRequiredForTrading == null && (kind.WillTrade(ThingDefOf.Steel) || kind.WillTrade(ThingDefOf.WoodLog))));

    private static Faction CaravanRequestFaction() => Find.FactionManager.AllFactionsVisible.FirstOrDefault(faction =>
        faction != Faction.OfPlayer && !faction.defeated && !faction.def.permanentEnemy &&
        faction.RelationKindWith(Faction.OfPlayer) == FactionRelationKind.Neutral && faction.PlayerGoodwill <= 60);

    private static void SetCaravanSettlement(HskFullGameplay fixtures, Map map, SessionFixtureAction action)
    {
        if (HasActionCaravanFixture(fixtures)) return;
        int tile = FindUnoccupiedNeighbor(map);
        if (tile < 0) return;
        bool trade = action == SessionFixtureAction.CreateTradingCaravan;
        var faction = trade ? CaravanTradeFaction() : CaravanRequestFaction();
        if (faction == null) return;
        var settlement = (Settlement)WorldObjectMaker.MakeWorldObject(WorldObjectDefOf.Settlement);
        settlement.Tile = tile;
        settlement.Name = "Quicktest Caravan Settlement";
        settlement.SetFaction(faction);
        Find.WorldObjects.Add(settlement);
        fixtures.ActionCaravanSettlement = settlement;

        CreateCargoCaravan(fixtures, tile, twoPawns: false);
        if (trade)
        {
            var trader = settlement.trader;
            trader.stock = new ThingOwner<Thing>(trader);
            var stockDef = settlement.TraderKind.WillTrade(ThingDefOf.Steel) ? ThingDefOf.Steel : ThingDefOf.WoodLog;
            AddFixtureStock(trader.stock, stockDef, 17);
            trader.everGeneratedStock = true;
            trader.lastStockGenerationTicks = Find.TickManager.TicksGame;
        }
        else if (settlement.GetComponent<TradeRequestComp>() is { } request)
        {
            fixtures.ActionCaravanGoodwill = Faction.OfPlayer.BaseGoodwillWith(faction);
            request.requestThingDef = ThingDefOf.Steel;
            request.requestCount = 4;
            request.expiration = Find.TickManager.TicksGame + 60000;
        }
    }

    internal static void ClearCaravanSettlement(HskFullGameplay fixtures)
    {
        if (fixtures.ActionCaravanSettlement is not { } oldSettlement) return;
        var settlement = Find.WorldObjects.SettlementBases.FirstOrDefault(candidate => candidate.ID == oldSettlement.ID);
        if (settlement != null)
        {
            foreach (var session in Multiplayer.WorldComp.trading.Where(session => session.trader == settlement).ToArray())
                Multiplayer.WorldComp.RemoveTradeSession(session);
            if (fixtures.ActionCaravanGoodwill is int goodwill && Faction.OfPlayer.BaseGoodwillWith(settlement.Faction) != goodwill)
            {
                Faction.OfPlayer.RelationWith(settlement.Faction).baseGoodwill = goodwill;
                settlement.Faction.RelationWith(Faction.OfPlayer).baseGoodwill = goodwill;
                Faction.OfPlayer.Notify_GoodwillSituationsChanged(settlement.Faction, false, null, null);
            }
            settlement.trader.stock?.ClearAndDestroyContents();
            settlement.Destroy();
        }
        fixtures.ActionCaravanGoodwill = null;
        fixtures.ActionCaravanSettlement = null;
    }

    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> WorldCaravanCases()
        {
            yield return ("mp-caravan-formation-roster", run => run.CaravanFormationRoster());
            yield return ("mp-caravan-banish-pawn", run => run.BanishCaravanPawn());
            yield return ("mp-caravan-abandon-thing", run => run.AbandonCaravanCargo(group: false, partial: false));
            yield return ("mp-caravan-abandon-thing-count", run => run.AbandonCaravanCargo(group: false, partial: true));
            yield return ("mp-caravan-abandon-group", run => run.AbandonCaravanCargo(group: true, partial: false));
            yield return ("mp-caravan-abandon-group-count", run => run.AbandonCaravanCargo(group: true, partial: true));
            yield return ("mp-caravan-settlement-trade", run => run.OpenSettlementTrade(gifts: false));
            yield return ("mp-caravan-settlement-trade-unfiltered", run => run.OpenSettlementTrade(gifts: false, applyTraderFilters: false));
            yield return ("mp-caravan-settlement-gifts", run => run.OpenSettlementTrade(gifts: true));
            yield return ("mp-caravan-fulfill-trade-request", run => run.FulfillTradeRequest());
            foreach (var scenario in SettlementLifecycleCases()) yield return scenario;
        }

        private Prepared CaravanFormationRoster()
        {
            var first = CaravanRosterPawn(fixtures, 0);
            var second = CaravanRosterPawn(fixtures, 1);
            if (first is not { Spawned: true, Downed: false } || second is not { Spawned: true, Downed: false } ||
                first.GetLord() != null || second.GetLord() != null || FindUnoccupiedNeighbor(map) < 0)
                return Prepared.Skip("no-available-caravan-roster");

            Lord Roster() => CaravanRoster(fixtures);
            string Membership() => (Roster()?.ownedPawns.SequenceEqual(new[] { first }) == true && second.GetLord() == null).ToString();
            var type = typeof(CaravanFormingUtility);
            return PrepareCaravanAction(SessionFixtureAction.BeginCaravanRoster, () => Membership() == "True",
                InvokeStep(1, null, Command(type, nameof(CaravanFormingUtility.LateJoinFormingCaravan)),
                    () => new object[] { second, Roster() },
                    () => (Roster()?.ownedPawns.SequenceEqual(new[] { first, second }) == true && second.GetLord() == Roster()).ToString(), "True"),
                InvokeStep(0, null, Command(type, nameof(CaravanFormingUtility.RemovePawnFromCaravan)),
                    () => new object[] { second, Roster(), true }, Membership, "True"),
                InvokeStep(1, null, Command(type, nameof(CaravanFormingUtility.StopFormingCaravan)),
                    () => new object[] { Roster() },
                    () => (Roster() == null && first.GetLord() == null && second.GetLord() == null && first.Spawned && second.Spawned).ToString(), "True"));
        }

        private Prepared BanishCaravanPawn()
        {
            var command = Command(typeof(PawnBanishUtility), nameof(PawnBanishUtility.Banish_NewTemp));
            Pawn Survivor() => fixtures.ActionCaravanPawns[0];
            Pawn Departing() => fixtures.ActionCaravanPawns[1];
            return PrepareCaravanAction(SessionFixtureAction.CreateSupplyCaravan,
                () => CargoReady() && ActionCaravan.PawnsListForReading.Count == 2,
                InvokeStep(1, null, command, () => new object[] { Departing(), ActionCaravan.Tile, false },
                    () => (ActionCaravan?.PawnsListForReading.SequenceEqual(new[] { Survivor() }) == true &&
                        Departing().GetCaravan() == null && Departing().Faction != Faction.OfPlayer &&
                        Survivor().inventory.innerContainer.TotalStackCountOfDef(ThingDefOf.Steel) == 8).ToString(), "True"));
        }

        private bool CargoReady() => ActionCaravan != null && fixtures.ActionCaravanCargo?.All(item =>
            CaravanInventoryUtility.GetOwnerOf(ActionCaravan, item) != null) == true;

        private Prepared AbandonCaravanCargo(bool group, bool partial)
        {
            var type = typeof(CaravanAbandonOrBanishUtility);
            string parent = partial ? nameof(CaravanAbandonOrBanishUtility.TryAbandonSpecificCountViaInterface) :
                nameof(CaravanAbandonOrBanishUtility.TryAbandonOrBanishViaInterface);
            var method = MpMethodUtil.GetLambda(type, parent,
                parentArgs: new[] { group ? typeof(TransferableImmutable) : typeof(Thing), typeof(Caravan) },
                lambdaOrdinal: !group && !partial ? 1 : 0);
            RequireRegistration(method);
            int Count(int index)
            {
                var item = fixtures.ActionCaravanCargo[index];
                return item.Destroyed && CaravanInventoryUtility.GetOwnerOf(ActionCaravan, item) == null ? 0 :
                    CaravanInventoryUtility.GetOwnerOf(ActionCaravan, item) != null ? item.stackCount : -1;
            }

            var step = new Step(players[group ? 0 : 1], null, method, () => () =>
            {
                var first = fixtures.ActionCaravanCargo[0];
                var cargo = new TransferableImmutable { things = fixtures.ActionCaravanCargo.Take(2).ToList() };
                if (partial)
                    DriveWindow<Dialog_Slider>(() =>
                    {
                        if (group) CaravanAbandonOrBanishUtility.TryAbandonSpecificCountViaInterface(cargo, ActionCaravan);
                        else CaravanAbandonOrBanishUtility.TryAbandonSpecificCountViaInterface(first, ActionCaravan);
                    }, dialog =>
                    {
                        if (dialog.confirmAction?.Method != method) throw new InvalidOperationException("Unexpected abandon-count callback.");
                        dialog.confirmAction(group ? 4 : 2);
                    });
                else
                    DriveWindow<Dialog_MessageBox>(() =>
                    {
                        if (group) CaravanAbandonOrBanishUtility.TryAbandonOrBanishViaInterface(cargo, ActionCaravan);
                        else CaravanAbandonOrBanishUtility.TryAbandonOrBanishViaInterface(first, ActionCaravan);
                    }, dialog =>
                    {
                        if (dialog.buttonAAction?.Method != method) throw new InvalidOperationException("Unexpected abandon-cargo callback.");
                        dialog.buttonAAction();
                    });
            }, () => $"{Count(0)}/{Count(1)}/{Count(2)}", group ? partial ? "0/4/11" : "0/0/11" : partial ? "1/5/11" : "0/5/11",
                TargetMatches: target => target?.GetType() == method.DeclaringType);
            return PrepareCaravanAction(SessionFixtureAction.CreateSupplyCaravan, CargoReady, step);
        }

        private Prepared OpenSettlementTrade(bool gifts, bool applyTraderFilters = true)
        {
            if (FindUnoccupiedNeighbor(map) < 0 || CaravanTradeFaction() == null)
                return Prepared.Skip("no-free-tile-or-trading-faction");
            var method = gifts ? RegisteredLambda(typeof(FactionGiftUtility), nameof(FactionGiftUtility.OfferGiftsCommand), 0) :
                RegisteredLambda(typeof(CaravanVisitUtility), nameof(CaravanVisitUtility.TradeCommand), 0);
            Settlement Settlement() => fixtures.ActionCaravanSettlement;
            var step = new Step(players[gifts ? 0 : 1], null, method, () => () =>
            {
                var command = (Command_Action)(gifts ? FactionGiftUtility.OfferGiftsCommand(ActionCaravan, Settlement()) :
                    CaravanVisitUtility.TradeCommand(ActionCaravan, applyTraderFilters ? Settlement().Faction : null,
                        applyTraderFilters ? Settlement().TraderKind : null));
                if (command.Disabled) throw new InvalidOperationException("Settlement trade command is disabled.");
                command.action();
            }, () => Multiplayer.WorldComp.trading.Count(session => session.trader == Settlement() && session.giftMode == gifts &&
                session.playerNegotiator.GetCaravan() == ActionCaravan).ToString(), "1",
                TargetMatches: target => target?.GetType() == method.DeclaringType);
            return PrepareCaravanAction(SessionFixtureAction.CreateTradingCaravan, () => CargoReady() && Settlement()?.CanTradeNow == true &&
                CaravanVisitUtility.SettlementVisitedNow(ActionCaravan) == Settlement(), step);
        }

        private Prepared FulfillTradeRequest()
        {
            if (FindUnoccupiedNeighbor(map) < 0 || CaravanRequestFaction() == null)
                return Prepared.Skip("no-free-tile-or-neutral-request-faction");
            var method = Command(typeof(TradeRequestComp), "Fulfill");
            TradeRequestComp Request() => fixtures.ActionCaravanSettlement?.GetComponent<TradeRequestComp>();
            int BaseGoodwill() => Faction.OfPlayer.BaseGoodwillWith(fixtures.ActionCaravanSettlement.Faction);
            int expectedGoodwill = 0;
            int Steel() => ActionCaravan.PawnsListForReading[0].inventory.innerContainer.TotalStackCountOfDef(ThingDefOf.Steel);
            int Silver() => ActionCaravan.PawnsListForReading[0].inventory.innerContainer.TotalStackCountOfDef(ThingDefOf.Silver);
            var step = new Step(players[1], null, method, () => () =>
            {
                var command = Request().GetCaravanGizmos(ActionCaravan).OfType<Command_Action>().Single();
                if (command.Disabled) throw new InvalidOperationException("Trade request command is disabled.");
                DriveWindow<Dialog_MessageBox>(command.action, dialog => dialog.buttonAAction());
            }, () => (!Request().ActiveRequest && Steel() == 4 && Silver() == 11 && BaseGoodwill() == expectedGoodwill).ToString(),
                "True", Details: () => $"request-active={Request().ActiveRequest}|steel={Steel()}|silver={Silver()}|goodwill={BaseGoodwill()}/{expectedGoodwill}",
                TargetMatches: target => ReferenceEquals(target, Request()));
            return PrepareCaravanAction(SessionFixtureAction.CreateRequestCaravan, () =>
            {
                if (!CargoReady() || Request()?.ActiveRequest != true ||
                    CaravanVisitUtility.SettlementVisitedNow(ActionCaravan) != fixtures.ActionCaravanSettlement) return false;
                expectedGoodwill = Mathf.Clamp(BaseGoodwill() + Faction.OfPlayer.CalculateAdjustedGoodwillChange(
                    fixtures.ActionCaravanSettlement.Faction, 12), -100, 100);
                return true;
            }, step);
        }
    }
}
