using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private const string Bench = "Rimatomics.Building_RimatomicsResearchBench";
    private const string Pad = "Rimatomics.Building_LaunchPad";
    private const string Upgrade = "Rimatomics.CompUpgradable";
    private const string Fixture = "DubsBadHygiene.Building_AssignableFixture";
    private const string GenderComp = "DubsBadHygiene.CompGenderRestrict";
    private const string Unused = "DubsBadHygiene.CompAssignableToPawn_FixtureUnused";
    private const string Irrigation = "DubsBadHygiene.CompIrrigationSprinkler";
    private const string Outlet = "DubsBadHygiene.CompSewageOutlet";
    private const string RodPath = "Rimatomics.reactorCore//TargetControlRodTo";
    private static readonly string[] FinalFixtureTypes = { Bench, Pad, Upgrade, GenderComp, Unused, Irrigation, Outlet };
    internal static bool NeedsRoom(string type) => type is Fixture or GenderComp or Unused;
    internal static bool NeedsPlantingSpace(string type) => type == Irrigation;
    private static bool HasUnusedAssignment() => DefDatabase<ThingDef>.AllDefs.Any(d =>
        d.category == ThingCategory.Building && d.comps?.Any(p => p.compClass?.FullName == Unused) == true);

    private sealed partial class Run
    {
        private static readonly (string Name, Func<Run, Prepared> Prepare)[] finalCases =
        {
            ("rimatomics-rod-control", r => r.ControlRod()),
            ("rimatomics-fill-fuel", r => r.FillCore(false)),
            ("rimatomics-fill-mox", r => r.FillCore(true)),
            ("rimatomics-storage-rod", r => r.StorageRod()),
            ("rimatomics-upgrade", r => r.UpgradePart()),
            ("rimatomics-warhead-timer", r => r.Warhead()),
            ("rimatomics-launch-order", r => r.LaunchOrder()),
            ("rimatomics-unload-shells", r => r.UnloadShell()),
            ("rimatomics-end-negotiation", r => r.EndNegotiation()),
            ("rimatomics-project-steps", r => r.ProjectSteps()),
            ("rimatomics-buy-project", r => r.BuyProject()),
            ("rimatomics-bench-trade", r => r.TradeRequest(Bench)),
            ("rimatomics-panel-trade", r => r.TradeRequest(ReactorPanel)),
            ("hygiene-room-gender", r => r.RoomGender(Fixture)),
            ("hygiene-comp-gender", r => r.RoomGender(GenderComp)),
            ("hygiene-unused-gender", r => r.RoomGender(Unused)),
            ("hygiene-unused-bed", r => r.AssignBed(Unused)),
            ("hygiene-irrigation-zone", r => r.IrrigationZone()),
            ("hygiene-sewage-outlet", r => r.DumpSewage()),
        };

        private Prepared ControlRod() => WithFixture(Reactor, (type, building, target) =>
        {
            var field = AccessTools.Field(type, "TargetControlRodTo");
            var handler = Sync.handlers.OfType<SyncField>().Single(h => h.memberPath == RodPath);
            float initial = (float)field.GetValue(target);
            bool shutdown = (bool)Field(target, "IsShutdown");
            float next = initial == 0.25f ? 0.5f : 0.25f;
            string Read() => Number((float)field.GetValue(target));
            Step Set(int actor, float value) => new(players[actor], target, field,
                () => () => handler.DoSync(target, value), Read, Number(value));
            var steps = new Queue<Step>();
            steps.Enqueue(Set(1, next));
            steps.Enqueue(InvokeStep(0, target, Command(type, "punchit"), () => Array.Empty<object>(),
                () => $"{Read()}/{Field(target, "IsShutdown")}", "1/False"));
            steps.Enqueue(Set(1, initial));
            if (shutdown) steps.Enqueue(InvokeStep(0, target, Command(type, "SCRAM"), () => Array.Empty<object>(),
                () => Field(target, "IsShutdown").ToString(), "True"));
            return steps;
        });

        private Prepared FillCore(bool mox)
        {
            Thing core = mox ? fixtures.ExtraFixtures.GetValueOrDefault("mox") : fixtures.SwitchBuildings.GetValueOrDefault(Reactor);
            if (core == null) return Prepared.Skip("missing-empty-reactor");
            var slots = (IList)Field(core, "SlotDesignations");
            var rods = (IEnumerable)Field(core, "FuelGridOwner");
            if (slots.Count == 0 || rods.Cast<Thing>().Any()) return Prepared.Skip("reactor-not-empty");
            string Read() => string.Join(",", rods.Cast<Thing>().OrderBy(t => (int)Field(t, "SlotID"))
                .Select(t => $"{Field(t, "SlotID")}/{t.def.defName}"));
            var def = (ThingDef)AccessTools.Field(AccessTools.TypeByName("Rimatomics.DubDef"),
                mox ? "FuelRodsMOX" : "FuelRods").GetValue(null);
            var step = InvokeStep(1, core, Command(AccessTools.TypeByName(Reactor), mox ? "maxMOXfuel" : "maxfuel"),
                () => Array.Empty<object>(), Read, string.Join(",", Enumerable.Range(0, slots.Count).Select(i => $"{i}/{def.defName}")));
            return new Prepared(new Queue<Step>(new[] { step }), core.thingIDNumber);
        }

        private Prepared StorageRod() => WithFixture("Rimatomics.Building_storagePool", (type, building, target) =>
        {
            var steps = new Queue<Step>();
            if (!fixtures.ExtraFixtures.TryGetValue("pool-rod", out var rod)) return steps;
            string Read() => $"{rod.thingIDNumber}/{Field(rod, "markedForRemove")}";
            foreach (bool value in new[] { true, false })
                steps.Enqueue(InvokeStep(value ? 1 : 0, target, Command(type, "ToggleDesignation"),
                    () => new object[] { rod, value }, Read, $"{rod.thingIDNumber}/{value}"));
            return steps;
        });

        private Prepared UpgradePart() => WithFixture(Upgrade, (type, building, target) =>
        {
            var steps = new Queue<Step>();
            var table = (IDictionary)Field(target, "Upgrades");
            var part = ((IEnumerable)Field(((ThingComp)target).props, "upgrades")).Cast<object>()
                .Select(u => Field(u, "project")).Where(p => p != null).Select(p => Field(p, "part")).OfType<ThingDef>()
                .OrderBy(d => d.defName, StringComparer.Ordinal).FirstOrDefault();
            if (part == null) return steps;
            var method = Command(type, "Toggers");
            var stateType = method.GetParameters()[1].ParameterType;
            object original = table[part] ?? Enum.Parse(stateType, "None");
            object next = Enum.Parse(stateType, original.ToString() == "Install" ? "None" : "Install");
            Step Set(int actor, object state) => InvokeStep(actor, target, method, () => new[] { part, state },
                () => table[part]?.ToString() ?? "absent", state.ToString());
            steps.Enqueue(Set(1, next));
            steps.Enqueue(Set(0, original));
            return steps;
        });

        private Prepared Warhead()
        {
            if (!fixtures.ExtraFixtures.TryGetValue("warhead", out var item)) return Prepared.Skip("missing-warhead");
            var type = AccessTools.TypeByName("Rimatomics.Item_FissionWarhead");
            var steps = new Queue<Step>();
            steps.Enqueue(InvokeStep(1, item, Command(type, "Arm"), () => new object[] { 120 },
                () => $"{Field(item, "armed")}/{Field(item, "countdown")}", $"True/{GenTicks.SecondsToTicks(120)}"));
            steps.Enqueue(InvokeStep(0, item, Command(type, "cancel"), () => Array.Empty<object>(),
                () => Field(item, "armed").ToString(), "False"));
            return new Prepared(steps, item.thingIDNumber);
        }

        private Prepared LaunchOrder() => WithFixture(Pad, (type, building, target) =>
        {
            var cell = fixtures.Wreck.Position;
            string State()
            {
                var dest = (GlobalTargetInfo)Property(target, "Target");
                return $"{dest.Map?.uniqueID}/{dest.Cell.x},{dest.Cell.z}/{Field(target, "launchPhase")}/{Field(target, "TickCounter")}";
            }
            return new Queue<Step>(new[] { InvokeStep(1, target, Command(type, "TryLaunch"),
                () => new object[] { map.Tile, new LocalTargetInfo(cell), map.uniqueID }, State,
                $"{map.uniqueID}/{cell.x},{cell.z}/hatch/{GenTicks.SecondsToTicks(2)}"),
                InvokeStep(0, null, Command(typeof(Run), nameof(RemoveTestLaunchPad)), () => new object[] { building },
                    () => building.Destroyed.ToString(), "True") });
        });

        [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
        private static void RemoveTestLaunchPad(Building pad)
        {
            if (Multiplayer.ExecutingCmds && pad != null && current?.fixtures?.SwitchBuildings.GetValueOrDefault(Pad) == pad)
                pad.Destroy(DestroyMode.Vanish);
        }

        private Prepared UnloadShell() => WithFixture(Railgun, (type, building, target) =>
        {
            var steps = new Queue<Step>();
            var gun = (ThingWithComps)Field(target, "gun");
            var ammo = gun.GetComp<CompChangeableProjectile>();
            if (ammo?.LoadedShell is not { } shell) return steps;
            int Count() => map.listerThings.ThingsOfDef(shell).Sum(t => t.stackCount);
            int expected = Count() + 1 + ((IList)Field(target, "magazine")).Cast<ThingDef>().Count(d => d == shell);
            steps.Enqueue(InvokeStep(1, target, Command(AccessTools.TypeByName(Weapon), "dumpShells"), () => Array.Empty<object>(),
                () => $"{ammo.LoadedShell == null}/{((IList)Field(target, "magazine")).Count}/{Count()}", $"True/0/{expected}"));
            return steps;
        });

        private Prepared EndNegotiation() => WithFixture(ReactorPanel, (type, building, target) =>
        {
            var steps = new Queue<Step>();
            if (fixtures.ExtraFixtures.GetValueOrDefault("negotiator") is not Pawn pawn || pawn.CurJobDef != JobDefOf.Wait) return steps;
            int job = pawn.CurJob.loadID;
            steps.Enqueue(InvokeStep(1, null, Command(type, "EndJob"), () => new object[] { pawn },
                () => (pawn.CurJob?.loadID == job).ToString(), "False"));
            return steps;
        });

        private Prepared RoomGender(string name) => WithFixture(name, (type, building, target) =>
        {
            var steps = new Queue<Step>();
            if (building.GetRoom() is not { TouchesMapEdge: false }) return steps;
            var gender = (Gender)Field(target, "gender");
            for (int i = 0; i < 3; i++)
            {
                gender = gender == Gender.None ? Gender.Female : gender == Gender.Female ? Gender.Male : Gender.None;
                steps.Enqueue(InvokeStep((i + 1) % 2, target, Command(type, "ToggleGender"), () => Array.Empty<object>(),
                    () => Field(target, "gender").ToString(), gender.ToString()));
            }
            return steps;
        });

        private Prepared IrrigationZone() => WithFixture(Irrigation, (type, building, target) =>
        {
            var steps = new Queue<Step>();
            var designator = DesignatorUtility.FindAllowedDesignator<Designator_ZoneAdd_Growing>();
            if (designator == null) return steps;
            var cells = ((IEnumerable<IntVec3>)Property(target, "SprayableCells")).Where(c => c.InBounds(map) &&
                map.zoneManager.ZoneAt(c) == null && designator.CanDesignateCell(c).Accepted).Distinct().ToArray();
            if (cells.Length == 0) return steps;
            var before = map.zoneManager.AllZones.Select(z => z.ID).ToHashSet();
            string State()
            {
                var planted = cells.Where(c => map.zoneManager.ZoneAt(c) is Zone_Growing).ToArray();
                foreach (var c in planted)
                    if (!before.Contains(map.zoneManager.ZoneAt(c).ID))
                        fixtures.IrrigationZones.Add(map.zoneManager.ZoneAt(c).ID);
                return string.Join(",", planted.Select(c => map.cellIndices.CellToIndex(c)));
            }
            steps.Enqueue(InvokeStep(1, target, Command(type, "MakeMatchingGrowZone"), () => Array.Empty<object>(),
                State, string.Join(",", cells.Select(c => map.cellIndices.CellToIndex(c)))));
            return steps;
        });

        private Prepared DumpSewage() => WithFixture(Outlet, (type, building, target) =>
        {
            var steps = new Queue<Step>();
            var args = new object[] { IntVec3.Invalid };
            if (!(bool)AccessTools.Method(type, "GetSewageDumpSpot").Invoke(target, args)) return steps;
            var spot = (IntVec3)args[0];
            var grid = Field(Field(Field(target, "PipeComp"), "MapComp"), "SewageGrid");
            var value = AccessTools.Method(grid.GetType(), "ValueAt", new[] { typeof(IntVec3) });
            int Read() => (int)value.Invoke(grid, new object[] { spot });
            steps.Enqueue(InvokeStep(1, target, Command(type, "godforce"), () => Array.Empty<object>(),
                () => Read().ToString(), (Read() + 25).ToString()));
            return steps;
        });
    }
}
