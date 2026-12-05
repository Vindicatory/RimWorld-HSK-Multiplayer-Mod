using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections;
using HarmonyLib;
using RimWorld.Planet;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    internal sealed record BuildingSwitch(string Type, string Method, string Field, bool TakesValue = false);
    internal static readonly BuildingSwitch[] BuildingSwitches =
    {
        new("Rimatomics.Building_storagePool", "ToggleLoading", "LoadingEnabled"),
        new("Rimatomics.Building_storagePool", "ToggleUnLoading", "UnLoadingEnabled"),
        new("Rimatomics.reactorCore", "togScram", "AutoScram"),
        new("Rimatomics.reactorCore", "togFlareScram", "FlareScram"),
        new("Rimatomics.reactorCore", "togBreederHotLoad", "BreederHotLoad"),
        new("Rimatomics.reactorCore", "fastfuel", "FastFuel"),
        new("Rimatomics.Building_PlutoniumProc", "faster", "FastMode"),
        new("Rimatomics.Building_EnergyWeapon", "CommandHoldFire", "holdFire"),
        new("DubsBadHygiene.CompAirconBaseUnit", "overtherm", "overrideThermostat"),
        new("DubsBadHygiene.CompBoiler", "Thermoride", "overrideThermostat"),
        new("DubsBadHygiene.CompHeatStore", "donkey", "IntThermostatControlled"),
        new("DubsBadHygiene.CompSepticTank", "SetAllow", "AllowDrain", true),
        new("DubsBadHygiene.Building_AssignableFixture", "ToggleColonists", "AllowColonists"),
        new("DubsBadHygiene.Building_AssignableFixture", "ToggleGuests", "AllowGuests"),
        new("DubsBadHygiene.Building_AssignableFixture", "ToggleSlaves", "AllowSlaves"),
        new("DubsBadHygiene.Building_AssignableFixture", "ToggleOccupancy", "OccupancyCheckInt"),
        new("DubsBadHygiene.Building_AssignableFixture", "ToggleAnimalsOnly", "AnimalsOnly", true),
    };

    private const string Weapon = "Rimatomics.Building_EnergyWeapon";
    private const string Temp = "DubsBadHygiene.DBHCompTempControl";
    private const string Radar = "Rimatomics.Building_Radar";
    private const string ConsoleType = "Rimatomics.WeaponsConsole";
    private const string Septic = "DubsBadHygiene.CompSepticTank";
    private const string Reactor = "Rimatomics.reactorCore";
    private const string ReactorPanel = "Rimatomics.ReactorControl";
    private const string Kick = "DubsBadHygiene.CompKickOver";
    private const string Water = "DubsBadHygiene.CompWaterStorage";
    private const string Railgun = "Rimatomics.Building_Railgun";
    private const string BedType = "RimWorld.Building_Bed";
    private const string Latrine = "DubsBadHygiene.Building_Latrine";
    private const string Composter = "DubsBadHygiene.Building_Composter";
    private const string Blockage = "DubsBadHygiene.CompBlockage";
    private const string Sewage = "DubsBadHygiene.CompSewageHandler";
    private sealed record Adjustment(string Type, string Field, string Increase, string Decrease, float Step, float Min, float Max);
    private static readonly Adjustment[] adjustments =
    {
        new("DubsBadHygiene.Building_FillableThing", "flowRate", "FlowUp", "FlowDown", 50, 50, 1000),
        new("DubsBadHygiene.CompSprinkler", "radius", "sprinkUp", "sprinkDown", 1, 1.9f, 6.9f),
        new("DubsBadHygiene.CompBoiler", "PowerMode", "RaisePow", "ReducePow", 1, 1, 0),
        new("DubsBadHygiene.CompAirconBaseUnit", "PowerMode", "raisepow", "droppow", 1, 1, 0),
        new("Rimatomics.Transformer", "Capacity", "uppers", "downers", 10000, 0, 0),
    };
    internal static IEnumerable<string> FixtureTypes => BuildingSwitches.Select(s => s.Type)
        .Concat(adjustments.Select(s => s.Type)).Concat(new[] { Temp, Radar, ConsoleType, ReactorPanel, Kick, Water, Railgun,
            BedType, Latrine, Composter, Blockage, Sewage }).Concat(FinalFixtureTypes).Distinct();

    private sealed partial class Run
    {
        private Prepared PrepareBuildingSwitch(BuildingSwitch spec)
        {
            if (!fixtures.SwitchBuildings.TryGetValue(spec.Type, out var building))
                return Prepared.Skip("building-fixture-unavailable:" + spec.Type);
            var type = AccessTools.TypeByName(spec.Type);
            var method = Command(type, spec.Method);
            var field = AccessTools.Field(type, spec.Field) ?? throw new MissingFieldException(spec.Type, spec.Field);
            object target = Receiver(type, building);
            bool Read() => (bool)field.GetValue(target);
            bool original = Read();
            Step Set(int actor, bool value) => InvokeStep(actor, target, method,
                () => spec.TakesValue ? new object[] { value } : Array.Empty<object>(),
                () => Read().ToString(), value.ToString());
            return new Prepared(new Queue<Step>(new[] { Set(1, !original), Set(0, original) }), building.thingIDNumber);
        }

        private static object Receiver(Type type, Building building) => type.IsInstanceOfType(building)
            ? building : building.AllComps.First(type.IsInstanceOfType);

        private Prepared WithFixture(string name, Func<Type, Building, object, Queue<Step>> make)
        {
            if (!fixtures.SwitchBuildings.TryGetValue(name, out var building))
                return Prepared.Skip("building-fixture-unavailable:" + name);
            var type = AccessTools.TypeByName(name);
            var steps = make(type, building, Receiver(type, building));
            return steps.Count == 0 ? Prepared.Skip("fixture-capability-unavailable:" + name)
                : new Prepared(steps, building.thingIDNumber);
        }

        private Prepared Adjust(Adjustment spec) => WithFixture(spec.Type, (type, building, target) =>
        {
            var steps = new Queue<Step>();
            float Read() => Convert.ToSingle(Field(target, spec.Field));
            float max = spec.Max != 0 ? spec.Max : target is ThingComp comp
                ? Convert.ToSingle(Field(comp.props, "PowerModes")) : Convert.ToSingle(Field(target, "MaxCap"));
            float start = Read();
            bool up = start + spec.Step <= max;
            float next = start + (up ? spec.Step : -spec.Step);
            if (next < spec.Min - 0.0001f || next > max + 0.0001f) return steps;
            void Move(int actor, string method, float expected) => steps.Enqueue(InvokeStep(actor, target,
                Command(type, method), () => Array.Empty<object>(), () => Number(Read()), Number(expected)));
            Move(1, up ? spec.Increase : spec.Decrease, next);
            Move(0, up ? spec.Decrease : spec.Increase, start);
            return steps;
        });

        private static string Number(float value) => value.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

        private Prepared Temperature() => WithFixture(Temp, (type, building, target) =>
        {
            var props = ((ThingComp)target).props;
            float Read() => Convert.ToSingle(Field(target, "targetTemperature"));
            float start = Read(), normal = Convert.ToSingle(Field(props, "defaultTargetTemperature"));
            float min = Convert.ToSingle(Field(props, "minTargetTemperature")), max = Convert.ToSingle(Field(props, "maxTargetTemperature"));
            float edge = normal == max ? min : max;
            var steps = new Queue<Step>();
            if (min >= max) return steps;
            void Send(int actor, string method, object[] args, float expected) => steps.Enqueue(InvokeStep(actor,
                target, Command(type, method), () => args, () => Number(Read()), Number(expected)));
            Send(1, "InterfaceChangeTargetTemperature", new object[] { edge - start + (edge == max ? 5 : -5) }, edge);
            Send(0, "resettemp", Array.Empty<object>(), normal);
            if (normal != start) Send(1, "InterfaceChangeTargetTemperature", new object[] { start - normal }, start);
            return steps;
        });

        private Prepared SepticThreshold() => WithFixture(Septic, (type, building, target) =>
        {
            float Read() => Convert.ToSingle(Field(target, "PcntToEmpty"));
            float start = Read(), next = start == 0.5f ? 0.75f : 0.5f;
            Step Set(int actor, float value) => InvokeStep(actor, target, Command(type, "SetPcntToEmpty"),
                () => new object[] { value }, () => Number(Read()), Number(value));
            return new Queue<Step>(new[] { Set(1, next), Set(0, start) });
        });

        private Prepared Camo() => WithFixture(Weapon, (type, building, target) =>
        {
            string Read() => (string)Field(target, "camoMode");
            string start = Read(), next = start == "snow" ? "desert" : "snow";
            return new Queue<Step>(new[]
            {
                InvokeStep(1, target, Command(type, "SetMode"), () => new object[] { next }, Read, next),
                InvokeStep(0, null, Command(AccessTools.TypeByName("Rimatomics.Building_LaunchPad"), "SetCamoMode"),
                    () => new object[] { building, start }, Read, start),
            });
        });

        private Prepared TargetOrder() => WithFixture(Weapon, (type, building, target) =>
        {
            var steps = new Queue<Step>();
            float min = Convert.ToSingle(Property(target, "RangeMin")), max = Convert.ToSingle(Property(target, "Range"));
            var cell = CellRect.WholeMap(map).Cells.FirstOrFallback(c => c.Standable(map) && !c.Fogged(map) &&
                c.GetThingList(map).Count == 0 && c.DistanceTo(building.Position) >= Math.Max(1, min) &&
                c.DistanceTo(building.Position) <= max, IntVec3.Invalid);
            if (!cell.IsValid) return steps;
            string Key(IntVec3 c) => $"{c.x},{c.z}";
            string Read() => ((LocalTargetInfo)Field(target, "forcedTarget")).IsValid
                ? Key(((LocalTargetInfo)Field(target, "forcedTarget")).Cell) : "clear";
            if (Read() != "clear") return steps;
            steps.Enqueue(InvokeStep(1, target, Command(type, "OrderAttack"), () => new object[] { new LocalTargetInfo(cell) }, Read, Key(cell)));
            steps.Enqueue(InvokeStep(0, target, Command(type, "CommandStopForceAttack"), () => Array.Empty<object>(), Read, "clear"));
            return steps;
        });

        private Prepared RailgunMission() => WithFixture(Railgun, (type, building, target) =>
        {
            var cell = fixtures.Wreck.Position;
            var steps = new Queue<Step>();
            string Read()
            {
                var goal = (GlobalTargetInfo)Field(target, "longTargetInt");
                return goal.IsValid ? $"{goal.Map?.uniqueID}/{goal.Cell.x},{goal.Cell.z}" : "clear";
            }
            if (Read() != "clear") return steps;
            var method = Command(type, "FireMission");
            Step Mission(int actor, LocalTargetInfo dest, string expected) => InvokeStep(actor, target, method,
                () => new object[] { map.Tile, dest, map.uniqueID }, Read, expected);
            steps.Enqueue(Mission(1, new LocalTargetInfo(cell), $"{map.uniqueID}/{cell.x},{cell.z}"));
            steps.Enqueue(Mission(0, LocalTargetInfo.Invalid, "clear"));
            return steps;
        });

        private Prepared ModePair(string name, string field, string enable, string disable) => WithFixture(name, (type, building, target) =>
        {
            bool Read() => (bool)Field(target, field);
            bool before = Read();
            Step Set(int actor, bool expected) => InvokeStep(actor, target, Command(type, expected ? enable : disable),
                () => Array.Empty<object>(), () => Read().ToString(), expected.ToString());
            return new Queue<Step>(new[] { Set(1, !before), Set(0, before) });
        });

        private Prepared ReactorId() => WithFixture(Reactor, (type, building, target) =>
        {
            string Read() => Property(target, "GreekID").ToString();
            int start = (int)Property(target, "GreekID");
            Step Set(int actor, int id) => InvokeStep(actor, null, Command(type, "SetGreekID"),
                () => new object[] { building, id }, Read, id.ToString());
            return new Queue<Step>(new[] { Set(1, start == 0 ? 1 : 0), Set(0, start) });
        });

        private Prepared RodSlot() => WithFixture(Reactor, (type, building, target) =>
        {
            var slots = (IList)Field(target, "SlotDesignations");
            var steps = new Queue<Step>();
            if (slots.Count == 0) return steps;
            int index = slots.Count - 1;
            var start = slots[index];
            var next = Enum.Parse(start.GetType(), start.ToString() == "Fuel" ? "None" : "Fuel");
            string State(object last) => string.Join(",", slots.Cast<object>().Take(index).Append(last));
            var changed = State(next);
            var original = State(start);
            Step Set(int actor, object value, string expected) => InvokeStep(actor, target, Command(type, "DesignateSlot"),
                () => new object[] { index, value }, () => State(slots[index]), expected);
            steps.Enqueue(Set(1, next, changed));
            steps.Enqueue(Set(0, start, original));
            return steps;
        });

        private Prepared HygieneDesignation(string name, string method, string field) => WithFixture(name, (type, building, target) =>
        {
            var def = (DesignationDef)AccessTools.Field(type.Assembly.GetType("DubsBadHygiene.DubDef", true), field).GetValue(null);
            bool Read() => map.designationManager.DesignationOn(building, def) != null;
            bool before = Read();
            Step Toggle(int actor, bool expected) => InvokeStep(actor, target, Command(type, method),
                () => Array.Empty<object>(), () => Read().ToString(), expected.ToString());
            return new Queue<Step>(new[] { Toggle(1, !before), Toggle(0, before) });
        });

        private Prepared AssignBed(string name = Fixture) => WithFixture(name, (type, building, target) =>
        {
            var steps = new Queue<Step>();
            if (!fixtures.SwitchBuildings.TryGetValue(BedType, out var bed)) return steps;
            string Read() => string.Join(",", ((IEnumerable)Field(target, "BedRefs"))?.Cast<Thing>().Select(b => b.thingIDNumber)
                ?? Enumerable.Empty<int>());
            if (Read() != "") return steps;
            steps.Enqueue(InvokeStep(1, target, Command(type, "SetBed"), () => name == Unused
                ? new object[] { new LocalTargetInfo(bed) } : new object[] { new LocalTargetInfo(bed), false },
                Read, bed.thingIDNumber.ToString()));
            steps.Enqueue(InvokeStep(0, target, Command(type, "ClearRef"), () => Array.Empty<object>(), Read, ""));
            return steps;
        });

        private Prepared FixtureChange(string name, string method, Func<object, object> read, Func<object, object> expected) =>
            WithFixture(name, (type, building, target) =>
            {
                var steps = new Queue<Step>();
                string Value(object obj) => Convert.ToString(obj, System.Globalization.CultureInfo.InvariantCulture);
                var after = Value(expected(target));
                if (Value(read(target)) == after) return steps;
                steps.Enqueue(InvokeStep(1, target, Command(type, method), () => Array.Empty<object>(), () => Value(read(target)), after));
                return steps;
            });

        private Prepared ResearchSwitch(string name, string method, string field) => WithFixture(name, (type, building, target) =>
        {
            var get = AccessTools.DeclaredMethod(AccessTools.TypeByName("Rimatomics.DubUtils"), "GetResearch");
            bool Read() => (bool)Field(get.Invoke(null, null), field);
            bool before = Read();
            Step Toggle(int actor, bool expected) => InvokeStep(actor, target, Command(type, method), () => Array.Empty<object>(),
                () => Read().ToString(), expected.ToString());
            return new Queue<Step>(new[] { Toggle(1, !before), Toggle(0, before) });
        });
    }
}
