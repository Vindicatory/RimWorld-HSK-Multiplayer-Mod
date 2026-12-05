using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Multiplayer.Client.Patches;
using Verse;

namespace Multiplayer.Client;

internal sealed record HskGateFixture(Building Sender, Building Receiver, int PassengerId, bool Reloaded)
{
    internal bool Dispatched { get; private set; }

    internal void RecordDispatch() => Dispatched = true;

    internal static FieldInfo Field(Building gate, string name) => AccessTools.Field(gate.GetType(), name);
    internal static int Charge(Building gate) => (int)Field(gate, "currentCapacitorCharge").GetValue(gate);
    internal static int Cost(Building gate) => (int)Field(gate, "requiredCapacitorCharge").GetValue(gate);

    internal static HskGateFixture Charged(Building sender, Building receiver, Pawn passenger)
    {
        foreach (var gate in new[] { sender, receiver })
        {
            if (Cost(gate) <= 0)
                throw new InvalidOperationException("The fixture gate has no charge requirement.");
            Field(gate, "chargeSpeed").SetValue(gate, 0);
            Field(gate, "currentCapacitorCharge").SetValue(gate, Cost(gate));
            gate.TickRare();
        }
        return new HskGateFixture(sender, receiver, passenger.thingIDNumber, false);
    }

    internal HskGateFixture AfterReload(Map map, bool reloaded)
    {
        Building Resolve(Building previous) => map.listerThings.AllThings.OfType<Building>()
            .FirstOrDefault(gate => gate.thingIDNumber == previous.thingIDNumber && gate.def == previous.def);
        var sender = Resolve(Sender);
        var receiver = Resolve(Receiver);
        return sender == null || receiver == null ? null : new HskGateFixture(sender, receiver, PassengerId, reloaded)
            { Dispatched = Dispatched };
    }
}

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private Prepared PrepareGate()
        {
            var fixture = fixtures.Gate;
            if (fixture == null)
                return Prepared.Skip("no-isolated-stargate-site");
            var sender = fixture.Sender;
            var receiver = fixture.Receiver;
            var id = fixture.PassengerId;
            var cargo = Current.Game.GetComponent<HskStargateCargo>();
            var staged = (List<Thing>)HskGateFixture.Field(sender, "listOfBufferThings").GetValue(sender);
            var entry = AccessTools.DeclaredMethod(typeof(HskStargateSync), "Execute");
            RequireRegistration(entry);
            var steps = new Queue<Step>();
            int faction = sender.Faction.loadID;
            int cost = HskGateFixture.Cost(sender);
            int receiveCost = HskGateFixture.Cost(receiver);
            string inTransit = $"|{id}|{faction}|off-map|0,{receiveCost}";
            string State()
            {
                string Ids(IEnumerable<Thing> things) => string.Join(",", things.Select(thing => thing.thingIDNumber));
                var passenger = map.mapPawns.AllPawnsSpawned.SingleOrDefault(pawn => pawn.thingIDNumber == id);
                string location = passenger == null ? "off-map" :
                    passenger.Position.InHorDistOf(receiver.Position, 5f) ? "at-receiver" : "on-map";
                string state = $"{Ids(staged)}|{Ids(cargo.Transit)}|{cargo.Owner}|{location}|{HskGateFixture.Charge(sender)},{HskGateFixture.Charge(receiver)}";
                if (!fixture.Reloaded && state == inTransit)
                    fixture.RecordDispatch();
                return state;
            }
            void Press(Building gate, string key, int player, string expected)
            {
                Action Control() => gate.GetGizmos().OfType<Command_Action>()
                    .SingleOrDefault(command => !command.Disabled && command.defaultLabel == key.Translate().ToString())?.action;
                steps.Enqueue(new Step(players[player], null, entry, Control, State, expected,
                    () => $"gate={gate.thingIDNumber}|passenger={id}|key={key}|cell={map.mapPawns.AllPawnsSpawned.FirstOrDefault(p => p.thingIDNumber == id)?.Position}"));
            }
            if (fixture.Reloaded)
            {
                if (!HskStargateTransfer.VerifyCheckpoint(fixture.Dispatched, inTransit, State))
                    return Prepared.Skip("stargate-no-dispatch-before-checkpoint");
                // The rare tick rebuilds the receiver gizmos after loading.
                receiver.TickRare();
                Press(receiver, "RecallSGLabel", 0, "||-1|at-receiver|0,0");
            }
            else
            {
                if (staged.Count != 0 || cargo.Transit.Count != 0 || cargo.Owner != -1)
                    return Prepared.Skip("stargate-cargo-in-use");
                var nearby = map.mapPawns.PawnsInFaction(sender.Faction).Where(p => p.Position.InHorDistOf(sender.Position, 3f)).ToArray();
                if (nearby.Length != 1 || nearby[0].thingIDNumber != id)
                    return Prepared.Skip("stargate-passenger-not-isolated");
                Press(sender, "AddColonistLabel", 0, $"{id}||-1|off-map|{cost},{receiveCost}");
                Press(sender, "DialOutLabel", 1, inTransit);
            }
            return new Prepared(steps, id);
        }
    }
}
