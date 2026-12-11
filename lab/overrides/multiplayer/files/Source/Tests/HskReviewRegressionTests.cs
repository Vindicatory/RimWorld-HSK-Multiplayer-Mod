using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using NUnit.Framework;
using Verse;

namespace Multiplayer.Tests
{
    [NonParallelizable]
    internal sealed class HskReviewRegressionTests
    {
        private readonly Harmony harmony = new("hsk.tests.compatibility-review");

        [TearDown]
        public void Reset()
        {
            Find.CurrentMap = null;
            harmony.UnpatchAll(harmony.Id);
            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = false;
            Client.Multiplayer.InInterface = false;
            Scribe.mode = LoadSaveMode.Inactive;
            Scribe.Values.Clear();
            DefDatabase<DesignationDef>.AllDefsListForReading.Clear();
            ThingMaker.Created = 0;
        }

        [Test]
        public void CounterRaidUsesTheAttackedMapEvenWithTheWorldViewOpen()
        {
            harmony.CreateClassProcessor(typeof(HskSimulationLocations.CounterRaid)).Patch();
            var raider = new CombatExtended.WorldObjects.HostilityRaider();
            var target = new Map();
            Find.CurrentMap = new Map();
            Assert.That(raider.TryRaid(target, 100), Is.SameAs(Find.CurrentMap));
            Client.Multiplayer.Client = new object();
            Assert.That(raider.TryRaid(target, 100), Is.SameAs(target));
            Find.CurrentMap = null;
            Assert.That(raider.TryRaid(target, 100), Is.SameAs(target));
        }

        [Test]
        public void WearableLightsFollowTheWearerCellAcrossMovementAndReload()
        {
            harmony.CreateClassProcessor(typeof(HskSimulationLocations.WearableLight)).Patch();
            var wearer = new Pawn { Position = new IntVec3(8), DrawPos = 7 };
            var helmet = new SK.ApparelWithMiningLight(wearer);
            var shield = new SK.Apparel_PowerArmorShield(wearer);
            Assert.That(helmet.SwitchOnLight(), Is.EqualTo(new IntVec3(7)));
            Client.Multiplayer.Client = new object();
            Assert.That(helmet.SwitchOnLight(), Is.EqualTo(wearer.Position));
            Assert.That(shield.SwitchOnLight(), Is.EqualTo(wearer.Position));
            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = true;
            wearer.Position = new IntVec3(9);
            Assert.That(shield.SwitchOnLight(), Is.EqualTo(wearer.Position));
        }

        [Test]
        public void InventoryAndPriorityHaulPreserveFiltersAndNeverSortTheSharedCache()
        {
            harmony.CreateClassProcessor(typeof(HskHaulCandidates.ModScanners)).Patch();
            harmony.CreateClassProcessor(typeof(HskHaulCandidates.Skip)).Patch();
            harmony.CreateClassProcessor(typeof(HskHaulCandidates.InventoryHaulTie)).Patch();
            Client.Multiplayer.Client = new object();
            var map = new Map();
            var pawn = new Pawn { Map = map };
            var first = new Thing { thingIDNumber = 1, Map = map };
            var second = new Thing { thingIDNumber = 2, Map = map };
            map.listerThings.Items.AddRange(new[] { second, first });
            map.listerHaulables.Cached.AddRange(new[] { second, first });

            var inventory = new PickUpAndHaul.WorkGiver_HaulToInventory();
            Assert.That(inventory.PotentialWorkThingsGlobal(pawn), Is.EqualTo(new[] { first, second }));
            Assert.That(map.listerHaulables.Cached, Is.EqualTo(new[] { second, first }));
            map.listerHaulables.Cached.Clear();
            var priority = new SK.WorkGiver_HaulPriorityMisc();
            Assert.That(priority.PotentialWorkThingsGlobal(pawn), Is.EqualTo(new[] { second }));
            Assert.That(priority.ShouldSkip(pawn), Is.False);
        }

        [Test]
        public void UrgentHaulingSeesNewDesignationsWithoutWaitingForTheLocalClock()
        {
            harmony.CreateClassProcessor(typeof(HskHaulCandidates.UrgentHaul)).Patch();
            Client.Multiplayer.Client = new object();
            var map = new Map();
            var pawn = new Pawn { Map = map };
            var eligible = new Thing { Map = map };
            var forbidden = new Thing { Map = map };
            var urgent = new DesignationDef { defName = "HaulUrgentlyDesignation" };
            DefDatabase<DesignationDef>.AllDefsListForReading.Add(urgent);
            map.listerHaulables.Forbidden.Add(forbidden);
            Assert.That(AllowTool.WorkGiver_HaulUrgently.Candidates(pawn), Is.Empty);
            map.designationManager.AllDesignations.Add(new Designation(urgent, new LocalTargetInfo(forbidden)));
            map.designationManager.AllDesignations.Add(new Designation(urgent, new LocalTargetInfo(eligible)));
            Assert.That(AllowTool.WorkGiver_HaulUrgently.Candidates(pawn), Is.EqualTo(new[] { eligible }));
            map.designationManager.AllDesignations.Clear();
            Assert.That(AllowTool.WorkGiver_HaulUrgently.Candidates(pawn), Is.Empty);
        }

        [Test]
        public void SharedLaserPlacementUsesMapBoundsAndCheckpointRestoresTheDetonation()
        {
            harmony.CreateClassProcessor(typeof(HskCeLaserBeam.Placement)).Patch();
            harmony.CreateClassProcessor(typeof(HskCeLaserBeam.Checkpoint)).Patch();
            var beam = new CombatExtended.Lasers.LaserBeamCE { Map = new Map() };
            var origin = new IntVec3(3);
            var impact = new IntVec3(7);
            Find.CameraDriver.View = new CellRect(5, 10);
            Assert.That(beam.SpawnBeam(origin, impact), Is.EqualTo(impact));
            Client.Multiplayer.Client = new object();
            Assert.That(beam.SpawnBeam(origin, impact), Is.EqualTo(origin));
            Assert.That(beam.SpawnBeam(new IntVec3(-1), impact), Is.EqualTo(impact));

            var launcher = new Thing();
            var weapon = new ThingDef();
            var graphic = new CombatExtended.Lasers.LaserBeamGraphicCE(8, launcher, weapon);
            Scribe.mode = LoadSaveMode.Saving;
            graphic.ExposeData();
            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = true;
            var restored = new CombatExtended.Lasers.LaserBeamGraphicCE();
            Scribe.mode = LoadSaveMode.LoadingVars;
            restored.ExposeData();
            Scribe.mode = LoadSaveMode.ResolvingCrossRefs;
            restored.ExposeData();
            Assert.That(restored.State, Is.EqualTo((8, launcher, weapon)));
        }

        [Test]
        public void BothFiringAndReloadingPlaceCasingsInTheActualShooterCell()
        {
            harmony.CreateClassProcessor(typeof(HskCombatQueries.Shot)).Patch();
            harmony.CreateClassProcessor(typeof(HskCombatQueries.CasingFilth)).Patch();
            Client.Multiplayer.Client = new object();
            var shooter = new Thing { Map = new Map(), Position = new IntVec3(7) };
            var verb = new CombatExtended.Verb_ShootCE(null) { Caster = shooter };
            verb.ExternalCallDropCasing();
            Assert.That(CombatExtended.CE_Utility.CasingCell, Is.EqualTo(7));
            shooter.Position = new IntVec3(9);
            verb.OnCastSuccessful();
            Assert.That(CombatExtended.CE_Utility.CasingCell, Is.EqualTo(9));
            Client.Multiplayer.InInterface = true;
            shooter.Position = new IntVec3(11);
            verb.ExternalCallDropCasing();
            Assert.That(CombatExtended.CE_Utility.CasingCell, Is.EqualTo(9));
        }

        [Test]
        public void CoreSkAllocatesCompostAndWrecksOnlyWhenTheySpawn()
        {
            harmony.CreateClassProcessor(typeof(HskCoreDeferredOutputs)).Patch();
            Client.Multiplayer.Client = new object();
            var composter = new SK.Building_Composter { Map = new Map() };
            var wreck = new SK.Events.Ticker_ORcounter { Map = new Map() };
            composter.TickRare();
            wreck.Tick();
            Assert.That(ThingMaker.Created, Is.Zero);

            composter.Ready = wreck.Ready = true;
            composter.TickRare();
            Assert.That(GenSpawn.Last?.stackCount, Is.EqualTo(25));
            wreck.Tick();
            Assert.That(GenSpawn.Last?.def, Is.SameAs(SK.ThingDefOfLocal.ShipWreck));
            Assert.That(ThingMaker.Created, Is.EqualTo(2));
        }
    }
}

namespace Verse
{
    internal sealed class DesignationDef { public string defName = ""; }
    internal sealed record Designation(DesignationDef def, LocalTargetInfo target);
    internal sealed class DesignationManager { public readonly List<Designation> AllDesignations = []; }

    internal readonly record struct CellRect(int MinX, int MaxX)
    {
        public static CellRect WholeMap(Map map) => new(0, 20);
        [MethodImpl(MethodImplOptions.NoInlining)]
        public bool Contains(IntVec3 cell) => cell.X >= MinX && cell.X <= MaxX;
    }

    internal sealed class CameraDriver
    {
        public CellRect View;
        public CellRect CurrentViewRect { [MethodImpl(MethodImplOptions.NoInlining)] get => View; }
    }

    internal static class Scribe_Defs
    {
        public static void Look<T>(ref T? value, string label) where T : class
        {
            if (Scribe.mode == LoadSaveMode.Saving && value != null) Scribe.Values[label] = value;
            if (Scribe.mode == LoadSaveMode.LoadingVars) value = Scribe.Values.GetValueOrDefault(label) as T;
        }
    }

    internal enum WipeMode { Vanish }

    internal static class ThingMaker
    {
        public static int Created;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Thing MakeThing(ThingDef def, ThingDef? stuff = null)
        {
            Created++;
            return new Thing { def = def };
        }
    }

    internal static class GenSpawn
    {
        public static Thing? Last;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Thing Spawn(Thing thing, IntVec3 cell, Map map, WipeMode wipeMode) => Last = thing;
    }
}

namespace PickUpAndHaul
{
    internal sealed class WorkGiver_HaulToInventory
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            var items = pawn.Map!.listerHaulables.ThingsPotentiallyNeedingHauling();
            items.Sort(new ThingPositionComparer());
            return items;
        }

        internal sealed class ThingPositionComparer : IComparer<Thing>
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            public int Compare(Thing? first, Thing? second) => 0;
        }
    }
}

namespace SK
{
    internal sealed class WorkGiver_HaulPriorityMisc
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn) =>
            pawn.Map!.listerHaulables.ThingsPotentiallyNeedingHauling().Where(thing => thing.thingIDNumber == 2);
        [MethodImpl(MethodImplOptions.NoInlining)]
        public bool ShouldSkip(Pawn pawn, bool forced = false) => pawn.Map!.listerHaulables.ThingsPotentiallyNeedingHauling().Count == 0;
    }

    internal static class ThingDefOfLocal
    {
        public static readonly ThingDef Compost = new();
        public static readonly ThingDef ShipWreck = new();
    }

    internal sealed class Building_Composter : Thing
    {
        public bool Ready;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void TickRare()
        {
            var output = ThingMaker.MakeThing(ThingDefOfLocal.Compost);
            output.stackCount = 25;
            if (Ready) GenSpawn.Spawn(output, Position, Map!, WipeMode.Vanish);
        }
    }
}

namespace SK.Events
{
    internal sealed class Ticker_ORcounter : Thing
    {
        public bool Ready;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Tick()
        {
            var wreck = ThingMaker.MakeThing(ThingDefOfLocal.ShipWreck);
            if (Ready) GenSpawn.Spawn(wreck, Position, Map!, WipeMode.Vanish);
        }
    }
}

namespace Verse
{
    internal static class IntVec3Utility
    {
        public static IntVec3 ToIntVec3(this int position) => new(position);
    }
}

namespace CombatExtended.WorldObjects
{
    internal sealed class HostilityRaider
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public Map? TryRaid(Map targetMap, float points) => Find.CurrentMap;
    }
}

namespace SK
{
    internal sealed class ApparelWithMiningLight(Pawn wearer)
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public IntVec3 SwitchOnLight() => wearer.DrawPos.ToIntVec3();
    }

    internal sealed class Apparel_PowerArmorShield(Pawn wearer)
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public IntVec3 SwitchOnLight() => wearer.DrawPos.ToIntVec3();
    }
}

namespace AllowTool
{
    internal static class WorkGiver_HaulUrgently
    {
        public static IReadOnlyList<Thing> Candidates(Pawn pawn) => GetHaulablesForPawn(pawn);
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static IReadOnlyList<Thing> GetHaulablesForPawn(Pawn pawn) => new[] { pawn };
    }
}

namespace CombatExtended.Lasers
{
    internal sealed class LaserBeamCE : Thing
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public IntVec3 SpawnBeam(IntVec3 origin, IntVec3 impact) =>
            Find.CameraDriver.CurrentViewRect.Contains(origin) ? origin : impact;
    }

    internal sealed class LaserBeamGraphicCE(int timer = 0, Thing? owner = null, ThingDef? weapon = null) : Thing
    {
        private int ticksToDetonation = timer;
        private Thing? launcher = owner;
        private ThingDef? equipmentDef = weapon;
        public (int, Thing?, ThingDef?) State => (ticksToDetonation, launcher, equipmentDef);
        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void ExposeData() { }
    }
}
