using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private Prepared PrepareFormation(bool squad)
        {
            var managerType = AccessTools.TypeByName("DefensivePositions.DefensivePositionsManager");
            if (managerType == null)
                return Prepared.Skip("defensive-positions-unavailable");
            var manager = AccessTools.Property(managerType, "Instance").GetValue(null);
            var steps = new Queue<Step>();
            var pawns = fixtures.Formation;
            string Ids(IEnumerable<Thing> members) => string.Join(",", members.Select(member => member.thingIDNumber));
            if (squad)
            {
                var handler = AccessTools.Field(managerType, "squadHandler").GetValue(manager);
                var type = handler.GetType();
                var find = AccessTools.Method(type, "TryFindSquad");
                object Squad(int slot) => find.Invoke(handler, new object[] { slot });
                int slot = Enumerable.Range(1, 9).FirstOrDefault(number => Squad(number) == null);
                if (slot == 0)
                    return Prepared.Skip("no-free-defensive-squad");
                string Read()
                {
                    var group = Squad(slot);
                    return group == null ? "absent" : Ids((List<Thing>)AccessTools.Field(group.GetType(), "members").GetValue(group));
                }
                var assign = AccessTools.Method(type, "ReassignSquadMembers");
                var clear = AccessTools.Method(type, "ClearSquad");
                RequireRegistration(assign);
                RequireRegistration(clear);
                void Assign(int actor, List<Thing> members) => steps.Enqueue(new Step(players[actor], handler, assign,
                    () => () => assign.Invoke(handler, new object[] { slot, members }), Read, Ids(members)));
                Assign(1, pawns.Cast<Thing>().ToList());
                Assign(0, new List<Thing> { pawns[1] });
                steps.Enqueue(new Step(players[1], handler, clear, () => () => clear.Invoke(handler, new object[] { slot }),
                    Read, "absent"));
            }
            else
            {
                var getHandler = AccessTools.Method(managerType, "GetHandlerForPawn");
                var handlers = pawns.Select(pawn => getHandler.Invoke(manager, new object[] { pawn })).ToArray();
                var type = handlers[0].GetType();
                var save = AccessTools.Method(type, "SetDefensivePosition");
                var clear = AccessTools.Method(type, "DiscardSavedPosition");
                var position = AccessTools.Method(type, "GetPosition");
                var options = AccessTools.Method(type, "GetGizmoContextMenuOptions");
                var recall = AccessTools.Method(type, "OnBasicGizmoAction");
                var order = AccessTools.DeclaredMethod(typeof(Verse.AI.Pawn_JobTracker), "TryTakeOrderedJob");
                RequireRegistration(save);
                RequireRegistration(clear);
                RequireRegistration(order);
                string Cells() => string.Join("|", handlers.Select(handler => position.Invoke(handler, new object[] { 0 })));
                var expected = pawns.Select(_ => IntVec3.Invalid).ToArray();
                if (Cells() != string.Join("|", expected))
                    throw new InvalidOperationException("Fresh formation pawns already have defensive positions.");
                Action Menu(object handler, int index) =>
                    ((IEnumerable<FloatMenuOption>)options.Invoke(handler, new object[] { 0, false })).ElementAt(index).action;
                for (int i = 0; i < pawns.Length; i++)
                {
                    var handler = handlers[i];
                    expected[i] = pawns[i].Position;
                    steps.Enqueue(new Step(players[1 - i], handler, save, () => Menu(handler, 0), Cells, string.Join("|", expected)));
                }
                for (int i = 0; i < pawns.Length; i++)
                {
                    var pawn = pawns[i];
                    var handler = handlers[i];
                    var cell = expected[i];
                    string Destination()
                    {
                        var job = pawn.CurJob;
                        if (job != null && (job.def.defName == "DPDraftToPosition" || job.def == JobDefOf.Goto))
                            return job.targetA.Cell.ToString();
                        return pawn.Drafted && pawn.Position == cell ? pawn.Position.ToString() : "no-defensive-order";
                    }
                    steps.Enqueue(new Step(players[i], pawn.jobs, order, () => () => recall.Invoke(handler, null),
                        Destination, cell.ToString(), () => $"pawn={pawn.thingIDNumber}|job={pawn.CurJob?.def.defName}|drafted={pawn.Drafted}"));
                }
                for (int i = 0; i < pawns.Length; i++)
                {
                    var handler = handlers[i];
                    expected[i] = IntVec3.Invalid;
                    steps.Enqueue(new Step(players[i], handler, clear, () => Menu(handler, 1), Cells, string.Join("|", expected)));
                }
            }
            return new Prepared(steps, pawns[0].thingIDNumber);
        }
    }
}
