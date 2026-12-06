using System;
using System.Collections.Generic;
using System.Linq;
using Multiplayer.Client.Persistent;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private static void SetCaravanFixture(HskFullGameplay fixtures, Map map, SessionFixtureAction action)
    {
        switch (action)
        {
            case SessionFixtureAction.CancelCaravanDeparture:
                var traveler = (Pawn)fixtures.ExtraFixtures["mp-traveler"];
                if (traveler.GetLord() is { LordJob: LordJob_FormAndSendCaravan } lord)
                    map.lordManager.RemoveLord(lord);
                break;
            case SessionFixtureAction.RemoveReformedCaravan:
                var reformer = (Pawn)fixtures.ExtraFixtures["mp-traveler"];
                if (reformer.GetCaravan() is { } reformed && reformed.PawnsListForReading.All(pawn => pawn == reformer))
                    RemoveFixtureCaravans(new[] { reformer });
                break;
            case SessionFixtureAction.CreateSplitCaravan:
                if (fixtures.SplitCaravanPawns != null) return;
                fixtures.SplitCaravanPawns = Enumerable.Range(0, 2).Select(_ => PawnGenerator.GeneratePawn(
                    new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, forceGenerateNewPawn: true,
                        canGeneratePawnRelations: false, dontGiveWeapon: true))).ToArray();
                CaravanMaker.MakeCaravan(fixtures.SplitCaravanPawns, Faction.OfPlayer, map.Tile, addToWorldPawnsIfNotAlready: true);
                break;
            case SessionFixtureAction.RemoveSplitCaravans:
                RemoveFixtureCaravans(fixtures.SplitCaravanPawns);
                fixtures.SplitCaravanPawns = null;
                break;
        }
    }

    internal static void RemoveFixtureCaravans(Pawn[] pawns)
    {
        if (pawns == null) return;
        var caravans = pawns.Select(pawn => pawn.GetCaravan()).Where(caravan => caravan != null).Distinct().ToArray();
        foreach (var caravan in caravans)
            if (caravan.PawnsListForReading.All(pawns.Contains))
            {
                caravan.RemoveAllPawns();
                caravan.Destroy();
            }
        foreach (var pawn in pawns)
            if (!pawn.Spawned && pawn.GetCaravan() == null && !pawn.Destroyed)
                pawn.Destroy(DestroyMode.Vanish);
    }

    private sealed partial class Run
    {
        private Prepared CaravanDeparture(bool reform)
        {
            if (OrderFixture("mp-traveler") is not Pawn { Spawned: true, Downed: false } pawn || pawn.GetLord() != null)
                return Prepared.Skip("no-available-caravan-colonist");
            var sessions = map.MpComp().sessionManager;
            if (sessions.GetFirstOfType<CaravanFormingSession>() != null) return Prepared.Skip("existing-caravan-session");
            var neighbors = new List<int>();
            Find.WorldGrid.GetTileNeighbors(map.Tile, neighbors);
            int destination = neighbors.OrderBy(tile => tile).FirstOrFallback(tile => Find.WorldPathGrid.Passable(tile), -1);
            if (destination < 0) return Prepared.Skip("no-passable-caravan-destination");

            CaravanFormingSession session = null;
            Transferable Traveler() => session.GetTransferableByThingId(pawn.thingIDNumber);
            var otherColonists = map.mapPawns.FreeColonistsSpawned.Where(other => other != pawn).ToArray();
            string Opened()
            {
                session = sessions.GetFirstOfType<CaravanFormingSession>();
                return (session != null && session.reform == reform && Traveler() != null).ToString();
            }
            string Committed() => (sessions.GetFirstOfType<CaravanFormingSession>() == null &&
                (reform ? pawn.GetCaravan() is { Faction: var faction } caravan && faction == Faction.OfPlayer &&
                    caravan.PawnsListForReading.SequenceEqual(new[] { pawn }) && otherColonists.All(other => other.Map == map) :
                    pawn.GetLord()?.LordJob is LordJob_FormAndSendCaravan)).ToString();
            var steps = new Queue<Step>();
            steps.Enqueue(InvokeStep(0, null, Command(typeof(DialogFormCaravanCtorPatch), "StartFormingCaravan"),
                () => new object[] { Faction.OfPlayer, map, reform, pawn.Position, null }, Opened, "True"));
            if (reform)
                steps.Enqueue(SessionEdit(0, Command(typeof(CaravanFormingSession), nameof(CaravanFormingSession.Reset)),
                    () => session, () => session.transferables.All(item => item.CountToTransfer == 0).ToString(), "True"));
            else
                steps.Enqueue(SessionEdit(1, Command(typeof(CaravanFormingSession), nameof(CaravanFormingSession.SetAutoSelectTravelSupplies)),
                    () => session, () => session.autoSelectTravelSupplies.ToString(), "False", false));
            steps.Enqueue(TransferSelection(1, () => session, Traveler, 1));
            steps.Enqueue(SessionEdit(0, Command(typeof(CaravanFormingSession), nameof(CaravanFormingSession.ChooseRoute)),
                () => session, () => session.destinationTile == destination &&
                    TransferableUtility.GetPawnsFromTransferables(session.transferables).SequenceEqual(new[] { pawn })
                    ? destination.ToString() : "unexpected-route-or-travelers", destination.ToString(), destination));
            steps.Enqueue(SessionEdit(1, Command(typeof(CaravanFormingSession), reform
                ? nameof(CaravanFormingSession.TryReformCaravan) : nameof(CaravanFormingSession.TryFormAndSendCaravan)),
                () => session, Committed, "True"));
            steps.Enqueue(SessionFixtureStep(reform ? SessionFixtureAction.RemoveReformedCaravan : SessionFixtureAction.CancelCaravanDeparture,
                () => (reform ? pawn.GetCaravan() == null : pawn.GetLord()?.LordJob is not LordJob_FormAndSendCaravan).ToString(), "True"));
            return new Prepared(steps, pawn.thingIDNumber);
        }

        private Prepared CaravanSplit()
        {
            CaravanSplittingSession Current() => Multiplayer.WorldComp.sessionManager.GetFirstOfType<CaravanSplittingSession>();
            if (Current() != null) return Prepared.Skip("existing-caravan-split");
            Caravan Original() => fixtures.SplitCaravanPawns[0].GetCaravan();
            Pawn Traveler() => fixtures.SplitCaravanPawns[1];
            CaravanSplittingSession session = null;
            Transferable Selection() => session.GetTransferableByThingId(Traveler().thingIDNumber);
            string Opened()
            {
                session = Current();
                return (session?.Caravan == Original() && Selection() != null).ToString();
            }
            Step Open() => InvokeStep(1, null, Command(typeof(CancelDialogSplitCaravanCtor), "CreateSplittingSession"),
                () => new object[] { Original() }, Opened, "True");
            System.Reflection.MethodInfo SplitMethod(string name) => Command(typeof(CaravanSplittingSession), name);
            return new Prepared(new Queue<Step>(new[]
            {
                SessionFixtureStep(SessionFixtureAction.CreateSplitCaravan,
                    () => (fixtures.SplitCaravanPawns?.Length == 2 && Original()?.PawnsListForReading.Count == 2).ToString(), "True"),
                Open(),
                TransferSelection(0, () => session, Selection, 1),
                SessionEdit(1, SplitMethod(nameof(CaravanSplittingSession.ResetSplittingSession)), () => session,
                    () => Selection().CountToTransfer.ToString(), "0"),
                SessionEdit(0, SplitMethod(nameof(CaravanSplittingSession.CancelSplittingSession)), () => session,
                    () => (Current() == null && Original().PawnsListForReading.Count == 2).ToString(), "True"),
                Open(),
                TransferSelection(0, () => session, Selection, 1),
                SessionEdit(1, SplitMethod(nameof(CaravanSplittingSession.AcceptSplitSession)), () => session,
                    () => (Current() == null && Original()?.PawnsListForReading.Count == 1 &&
                        Traveler().GetCaravan() is { } split && split != Original() && split.PawnsListForReading.Count == 1).ToString(), "True"),
                SessionFixtureStep(SessionFixtureAction.RemoveSplitCaravans, () => (fixtures.SplitCaravanPawns == null).ToString(), "True"),
            }), -1);
        }
    }
}
