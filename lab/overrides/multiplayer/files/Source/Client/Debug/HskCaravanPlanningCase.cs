using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Multiplayer.Client.Persistent;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private Prepared CaravanPlanning()
        {
            var sessions = map.MpComp().sessionManager;
            if (sessions.GetFirstOfType<CaravanFormingSession>() != null)
                return Prepared.Skip("existing-caravan-session");
            var neighbors = new List<int>();
            Find.WorldGrid.GetTileNeighbors(map.Tile, neighbors);
            int destination = neighbors.OrderBy(tile => tile).FirstOrFallback(tile => Find.WorldPathGrid.Passable(tile), -1);
            if (destination < 0)
                return Prepared.Skip("no-passable-caravan-route");

            var pawn = fixtures.Opener;
            if (!pawn.Spawned || pawn.Map != map || pawn.Downed)
                return Prepared.Skip("no-available-route-planning-colonist");
            var start = Command(typeof(DialogFormCaravanCtorPatch), "StartFormingCaravan");
            CaravanFormingSession session = null;
            string Started()
            {
                session = sessions.GetFirstOfType<CaravanFormingSession>();
                return (session != null && session.map == map && session.faction == Faction.OfPlayer && !session.reform &&
                    session.GetTransferableByThingId(pawn.thingIDNumber) != null).ToString();
            }

            var countHandler = Sync.handlers.OfType<SyncField>().Single(handler =>
                handler.targetType == typeof(MpTransferableReference) &&
                handler.memberPath.EndsWith("/CountToTransfer", StringComparison.Ordinal));
            var countProperty = AccessTools.Property(typeof(MpTransferableReference), nameof(MpTransferableReference.CountToTransfer));
            Transferable Selection() => session.GetTransferableByThingId(pawn.thingIDNumber);
            var steps = new Queue<Step>();
            steps.Enqueue(InvokeStep(1, null, start,
                () => new object[] { Faction.OfPlayer, map, false, pawn.Position, null }, Started, "True"));
            steps.Enqueue(Edit(0, nameof(CaravanFormingSession.SetAutoSelectTravelSupplies), () => session.autoSelectTravelSupplies.ToString(), "False", false));
            steps.Enqueue(new Step(players[1], null, countProperty,
                () => () => countHandler.DoSync(new MpTransferableReference(session, Selection()), 1),
                () => Selection().CountToTransfer.ToString(), "1",
                TargetMatches: actual => actual is MpTransferableReference reference && ReferenceEquals(reference.session, session) &&
                    ReferenceEquals(reference.transferable, Selection()), FieldHandler: countHandler));
            steps.Enqueue(Edit(0, nameof(CaravanFormingSession.ChooseRoute), () => session.destinationTile.ToString(), destination.ToString(), destination));
            steps.Enqueue(Edit(1, nameof(CaravanFormingSession.Reset), () => session.transferables.All(item => item.CountToTransfer == 0).ToString(), "True"));
            steps.Enqueue(Edit(0, nameof(CaravanFormingSession.Cancel), () => (sessions.GetFirstOfType<CaravanFormingSession>() == null).ToString(), "True"));
            return new Prepared(steps, pawn.thingIDNumber);

            Step Edit(int actor, string name, Func<string> read, string expected, params object[] args)
            {
                var method = Command(typeof(CaravanFormingSession), name);
                return new Step(players[actor], null, method, () => () => method.Invoke(session, args),
                    read, expected, TargetMatches: target => ReferenceEquals(target, session));
            }
        }
    }
}
