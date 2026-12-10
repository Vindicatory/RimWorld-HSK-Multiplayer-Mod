using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using SK;
using SK.Events;
using Verse;

namespace Multiplayer.Tests
{
    public class HskCoreSimulationRandomTests
    {
        private readonly Harmony harmony = new("hsk-lab.tests.core-simulation-random");
        private readonly Map map = new();

        [OneTimeSetUp]
        public void InstallPatches()
        {
            foreach (var patch in typeof(HskCoreSimulationRandom).GetNestedTypes(BindingFlags.NonPublic))
                if (patch.IsDefined(typeof(HarmonyPatch)))
                    harmony.CreateClassProcessor(patch).Patch();
        }

        [OneTimeTearDown]
        public void UninstallPatches() => harmony.UnpatchAll(harmony.Id);

        [SetUp]
        public void Setup()
        {
            Client.Multiplayer.Client = new object();
            RimWorld.WorkGiver.SpeculativeIds = 0;
            Rand.State = 100;
            UnityEngine.Random.Result = 3;
            Scribe.Values.Clear();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MedicalAndOtherWorkIsNotProbedByTheRefuelThrottle(bool reloading)
        {
            if (reloading)
            {
                Client.Multiplayer.Client = null;
                Client.Multiplayer.reloading = true;
            }
            bool allowed = true;
            var patient = new RimWorld.WorkGiver { OffersJob = true };
            Assert.That(Patch_JobGiver_Work_PawnCanUseWorkGiver.Prefix(patient, ref allowed), Is.True);
            Assert.That(allowed, Is.True);
            Assert.That(RimWorld.WorkGiver.SpeculativeIds, Is.Zero);
            Assert.That(Rand.State, Is.EqualTo(100));
        }

        [Test]
        public void PreservesTheTwoRefuelThrottlesAndSinglePlayerBehavior()
        {
            foreach (var scanner in new RimWorld.WorkGiver[] { new RimWorld.WorkGiver_Refuel(), new RimWorld.WorkGiver_Refuel_Turret() })
            {
                bool allowed = true;
                Assert.That(Patch_JobGiver_Work_PawnCanUseWorkGiver.Prefix(scanner, ref allowed), Is.False);
                Assert.That(allowed, Is.False);
            }
            Client.Multiplayer.Client = null;
            bool result = false;
            Assert.That(Patch_JobGiver_Work_PawnCanUseWorkGiver.Prefix(new RimWorld.WorkGiver { OffersJob = true }, ref result), Is.True);
            Assert.That(RimWorld.WorkGiver.SpeculativeIds, Is.EqualTo(1));
            Assert.That(Rand.State, Is.EqualTo(101));
        }

        [TearDown]
        public void Reset()
        {
            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = false;
            Scribe.mode = LoadSaveMode.Inactive;
            Find.CurrentMap = null;
        }

        [TestCase("nuclear", 500, 700, true)]
        [TestCase("orbital", 500, 700, true)]
        [TestCase("razor", 120, 200, true)]
        [TestCase("meteor", 220, 300, false)]
        public void ImpactUsesSharedRandomAndResumesSavedCountdown(string kind, int min, int max, bool usesUnity)
        {
            TestIncoming host = NewIncoming(kind);
            host.SpawnSetup(map, false);
            int expected = min + 101 % (max - min);
            Assert.That(host.Countdown, Is.EqualTo(expected));
            Assert.That(Rand.State, Is.EqualTo(101));

            Rand.State = 100;
            UnityEngine.Random.Result = 21;
            TestIncoming client = NewIncoming(kind);
            client.SpawnSetup(map, false);
            Assert.That(client.Countdown, Is.EqualTo(host.Countdown));

            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = true;
            client.Countdown = 5;
            client.SpawnSetup(map, true);
            Assert.That(client.Countdown, Is.EqualTo(5));
            Assert.That(client.SpawnCount, Is.EqualTo(2));
            Assert.That(Rand.State, Is.EqualTo(101));

            if (usesUnity)
            {
                Client.Multiplayer.reloading = false;
                client.SpawnSetup(map, false);
                Assert.That(client.Countdown, Is.EqualTo(min + 21));
            }
        }

        [Test]
        public void QuakeUsesSharedDamageAndTimingRollsAndTargetsTheEventMap()
        {
            var quake = new Ticker_EQcounter();
            quake.SpawnSetup(map, false);
            Assert.That(quake.Timers, Is.EqualTo(new[] { 501, 182, 253 }));
            quake.Tick();
            Assert.That(quake.Damage, Is.EqualTo(5));
            Assert.That(quake.Timers, Is.EqualTo(new[] { 501, 75, 276 }));

            Find.CurrentMap = new Map();
            quake.ExecIncident();
            Assert.That(quake.Target, Is.SameAs(map));
            quake.SpawnSetup(map, true);
            Assert.That(quake.Timers, Is.EqualTo(new[] { 501, 75, 276 }));
            Assert.That(Rand.State, Is.EqualTo(106));
        }

        [Test]
        public void OngoingNuclearImpactKeepsItsRemainingLifetimeAndWarning()
        {
            var original = new NuclearStrikeIncoming { Countdown = 0, SmokeTicks = 42, WarningShown = true };
            Scribe.mode = LoadSaveMode.Saving;
            original.ExposeData();

            var loaded = new NuclearStrikeIncoming { Countdown = 0 };
            Scribe.mode = LoadSaveMode.LoadingVars;
            loaded.ExposeData();
            loaded.SpawnSetup(map, true);
            Assert.That(loaded.Countdown, Is.Zero);
            Assert.That(loaded.SmokeTicks, Is.EqualTo(42));
            Assert.That(loaded.WarningShown, Is.True);
            Assert.That(Rand.State, Is.EqualTo(100));
        }

        [TestCase(false, 15, 25, 8)]
        [TestCase(true, 15, 30, 30)]
        public void StormSpawnersShareTheirRollsAndPreserveAnExhaustedSave(bool razor, int min, int max, int waveLimit)
        {
            TestSpawner spawner = NewSpawner(razor, 7);
            spawner.SpawnSetup(map, false);
            Assert.That(spawner.Remaining, Is.EqualTo(min + 101 % (max - min)));
            Rand.State = 102;
            spawner.TickRare();
            Assert.That(spawner.WaveSize, Is.EqualTo(1 + 104 % (waveLimit - 1)));

            spawner.Remaining = 0;
            Scribe.mode = LoadSaveMode.Saving;
            spawner.ExposeData();
            TestSpawner loaded = NewSpawner(razor, 14);
            Scribe.mode = LoadSaveMode.LoadingVars;
            loaded.ExposeData();
            loaded.SpawnSetup(map, true);
            Assert.That(loaded.Remaining, Is.Zero);

            Scribe.Values.Clear();
            TestSpawner legacy = NewSpawner(razor, 12);
            legacy.ExposeData();
            legacy.SpawnSetup(map, true);
            Assert.That(legacy.Remaining, Is.EqualTo(min));
            Assert.That(Rand.State, Is.EqualTo(104));
        }

        [Test]
        public void FishTrapsUseSharedRandomForEachCatchAndKeepAReadyTrapReadyOnLoad()
        {
            var host = new Building_FishTrap(4);
            host.SpawnSetup(map, false);
            host.CatchFish();
            var client = new Building_FishTrap(12);
            Rand.State = 100;
            client.SpawnSetup(map, false);
            client.CatchFish();
            Assert.That(client.Countdown, Is.EqualTo(host.Countdown));
            Assert.That(Rand.State, Is.EqualTo(104));

            client.Countdown = 0;
            client.SpawnSetup(map, true);
            Assert.That(client.Countdown, Is.Zero);
            Assert.That(client.SpawnCount, Is.EqualTo(2));
            Assert.That(client.ComponentsReady, Is.True);
            Assert.That(Rand.State, Is.EqualTo(104));

            Client.Multiplayer.Client = null;
            client.CatchFish();
            Assert.That(client.Countdown, Is.EqualTo(26));
            Assert.That(Rand.State, Is.EqualTo(104));
        }

        private static TestIncoming NewIncoming(string kind) => kind switch
        {
            "nuclear" => new NuclearStrikeIncoming(),
            "orbital" => new OrbitalStrikeIncoming(),
            "razor" => new RazorRainIncoming(),
            "meteor" => new MeteorIncoming(),
            _ => throw new ArgumentException(nameof(kind)),
        };

        private static TestSpawner NewSpawner(bool razor, int value) => razor
            ? new Thing_RazorSpawner(value) : new Thing_MeteorSpawner(value);
    }

    public class HskCeSmokeClockTests
    {
        private readonly Harmony harmony = new("hsk-lab.tests.ce-smoke-clock");

        [OneTimeSetUp]
        public void InstallPatch() => harmony.CreateClassProcessor(typeof(HskCeSmokeClock)).Patch();

        [OneTimeTearDown]
        public void RemovePatch() => harmony.UnpatchAll(harmony.Id);

        [TearDown]
        public void Reset()
        {
            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = false;
        }

        [Test]
        public void SmokeDiffusesOnTheSameTickAfterReloadWithoutSpendingRandomness()
        {
            var map = new Map();
            var original = new CombatExtended.Smoke { thingIDNumber = 74 };
            Client.Multiplayer.Client = new object();
            Rand.State = 100;
            original.SpawnSetup(map, false);
            Assert.That(original.Offset, Is.EqualTo(14));
            Assert.That(original.DiffusesOn(16), Is.True);
            Assert.That(Rand.State, Is.EqualTo(100));

            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = true;
            Rand.State = 240;
            var loaded = new CombatExtended.Smoke { thingIDNumber = 74 };
            loaded.SpawnSetup(map, true);
            Assert.That(loaded.Offset, Is.EqualTo(original.Offset));
            Assert.That(loaded.SpawnCount, Is.EqualTo(1));
            Assert.That(Rand.State, Is.EqualTo(240));

            Client.Multiplayer.reloading = false;
            loaded.SpawnSetup(map, false);
            Assert.That(loaded.Offset, Is.EqualTo(1));
            Assert.That(Rand.State, Is.EqualTo(241));
        }
    }
}

namespace CombatExtended
{
    internal sealed class Smoke : Thing
    {
        private int updateTickOffset;
        public int Offset => updateTickOffset;
        public bool DiffusesOn(int tick) => (tick + updateTickOffset) % 30 == 0;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            updateTickOffset = Rand.Range(0, 30);
            base.SpawnSetup(map, respawningAfterLoad);
        }
    }
}

namespace SK
{
    internal sealed class FixedRandom(int value) : Random
    {
        public override int Next(int maxValue) => maxValue == 0 ? 0 : value % maxValue;
        public override int Next(int minValue, int maxValue) => minValue + Next(maxValue - minValue);
    }

    internal sealed class Building_FishTrap(int value) : Building
    {
        private readonly Random rnd = new FixedRandom(value);
        private int ticksToCatch;
        public int Countdown { get => ticksToCatch; set => ticksToCatch = value; }
        public bool ComponentsReady { get; private set; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            ComponentsReady = true;
            if (ticksToCatch > 0)
                return;
            ticksToCatch = rnd.Next(24) + rnd.Next(0);
        }

        public void CatchFish() => PlaceProduct();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void PlaceProduct() => ticksToCatch = rnd.Next(24) + rnd.Next(24) + rnd.Next(5);
    }
}

namespace SK.Events
{
    internal abstract class TestIncoming : Thing
    {
        protected int ticksToImpact;
        public int Countdown { get => ticksToImpact; set => ticksToImpact = value; }
    }

    internal sealed class NuclearStrikeIncoming : TestIncoming
    {
        private int tickssmoke = 1200;
        private bool soundPlayed;
        public int SmokeTicks { get => tickssmoke; set => tickssmoke = value; }
        public bool WarningShown { get => soundPlayed; set => soundPlayed = value; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            ticksToImpact = UnityEngine.Random.Range(500, 700);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void ExposeData() => base.ExposeData();
    }

    internal sealed class OrbitalStrikeIncoming : TestIncoming
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            ticksToImpact = UnityEngine.Random.Range(500, 700);
        }
    }

    internal sealed class RazorRainIncoming : TestIncoming
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            ticksToImpact = UnityEngine.Random.Range(120, 200);
        }
    }

    internal sealed class MeteorIncoming : TestIncoming
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            ticksToImpact = Rand.Range(220, 300);
        }
    }

    internal sealed class Ticker_EQcounter : Building
    {
        public int[] Timers { get; } = new int[3];
        public int Damage { get; private set; }
        public Map? Target { get; private set; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            Timers[0] = UnityEngine.Random.Range(500, 600);
            Timers[1] = UnityEngine.Random.Range(140, 200);
            Timers[2] = UnityEngine.Random.Range(250, 350);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Tick()
        {
            Damage = UnityEngine.Random.Range(5, 7);
            Timers[1] = UnityEngine.Random.Range(70, 90);
            Timers[2] = UnityEngine.Random.Range(270, 280);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ExecIncident() => Target = Find.CurrentMap;
    }

    internal abstract class TestSpawner(int value) : ThingWithComps
    {
        protected readonly Random random = new FixedRandom(value);
        public abstract int Remaining { get; set; }
        public int WaveSize { get; protected set; }
        public abstract void TickRare();
    }

    internal sealed class Thing_MeteorSpawner(int value) : TestSpawner(value)
    {
        private int numMeteorEventCount;
        public override int Remaining { get => numMeteorEventCount; set => numMeteorEventCount = value; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            numMeteorEventCount = random.Next(15, 25);
            base.SpawnSetup(map, respawningAfterLoad);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void TickRare()
        {
            if (random.Next(2) == 1)
                DoMeteorEvent();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void DoMeteorEvent() => WaveSize = random.Next(1, 8);
    }

    internal sealed class Thing_RazorSpawner(int value) : TestSpawner(value)
    {
        private int numRazorEventCount;
        public override int Remaining { get => numRazorEventCount; set => numRazorEventCount = value; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            numRazorEventCount = random.Next(15, 30);
            base.SpawnSetup(map, respawningAfterLoad);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void TickRare()
        {
            if (random.Next(2) == 1)
                DoRazorRainEvent();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void DoRazorRainEvent() => WaveSize = random.Next(1, 30);
    }
}

namespace UnityEngine
{
    internal static class Random
    {
        public static int Result;
        public static float value => Result / 100f;
        public static Vector2 insideUnitCircle => new(value, 0f);
        public static int Range(int min, int max) => min + Result % (max - min);
    }

    internal readonly record struct Vector2(float x, float y);
}

namespace RimWorld
{
    internal class WorkGiver
    {
        public static int SpeculativeIds;
        public bool OffersJob;

        public virtual object? NonScanJob()
        {
            if (!OffersJob) return null;
            _ = Rand.Int;
            SpeculativeIds++;
            return new object();
        }
    }

    internal sealed class WorkGiver_Refuel : WorkGiver { }
    internal sealed class WorkGiver_Refuel_Turret : WorkGiver { }
}

namespace SK
{
    internal static class Patch_JobGiver_Work_PawnCanUseWorkGiver
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Prefix(RimWorld.WorkGiver giver, ref bool allowed)
        {
            if (giver.NonScanJob() == null && giver is RimWorld.WorkGiver_Refuel or RimWorld.WorkGiver_Refuel_Turret)
            {
                allowed = false;
                return false;
            }
            return true;
        }
    }
}

namespace Verse
{
    internal enum LoadSaveMode { Inactive, Saving, LoadingVars, ResolvingCrossRefs, PostLoadInit }

    internal static class Scribe
    {
        public static readonly Dictionary<string, object> Values = new();
        public static LoadSaveMode mode;
        public static readonly ScribeLoader loader = new();
    }

    internal sealed class ScribeLoader
    {
        public System.Xml.XmlNode? curXmlParent;
    }

    internal static class Scribe_Values
    {
        public static void Look<T>(ref T value, string label, T defaultValue, bool forceSave = false) where T : notnull
        {
            if (Scribe.mode == LoadSaveMode.Saving && (forceSave || !EqualityComparer<T>.Default.Equals(value, defaultValue)))
                Scribe.Values[label] = value;
            if (Scribe.mode == LoadSaveMode.LoadingVars)
                value = Scribe.Values.TryGetValue(label, out var saved) ? (T)saved : defaultValue;
        }
    }
}
