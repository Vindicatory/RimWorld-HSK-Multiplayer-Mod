using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client;
using Multiplayer.Client.Desyncs;
using Verse;

namespace Multiplayer.Tests
{
    public class PawnCallRandomTests
    {
        private readonly Harmony harmony = new("multiplayer.tests.pawn-call-random");

        [OneTimeSetUp]
        public void InstallPatch() => harmony.CreateClassProcessor(typeof(PawnCallRandomPatch)).Patch();

        [OneTimeTearDown]
        public void RemovePatch() => harmony.UnpatchAll(harmony.Id);

        [SetUp]
        public void Reset()
        {
            Client.Multiplayer.Client = null;
            Rand.State = 100;
            DeferredStackTracing.ignoreTraces = 0;
        }

        [Test]
        public void ExtraSoundTicksDoNotChangeTheNextGameplayDraw()
        {
            Client.Multiplayer.Client = new object();
            var tracker = new Pawn_CallTracker();
            int drawWithoutSound = Rand.Next();
            Rand.State = 100;

            for (int i = 0; i < 4; i++)
                tracker.CallTrackerTick();

            Assert.That(tracker.Calls, Is.EqualTo(4));
            Assert.That(tracker.TraceSuppressed, Is.True);
            Assert.That(Rand.Next(), Is.EqualTo(drawWithoutSound));
            Assert.That(DeferredStackTracing.ignoreTraces, Is.Zero);
        }

        [Test]
        public void RestoresStateWhenTheSoundTickThrows()
        {
            Client.Multiplayer.Client = new object();
            var tracker = new Pawn_CallTracker { ThrowOnTick = true };

            Assert.Throws<InvalidOperationException>(() => tracker.CallTrackerTick());
            Assert.That(Rand.State, Is.EqualTo(100));
            Assert.That(DeferredStackTracing.ignoreTraces, Is.Zero);
        }

        [Test]
        public void SinglePlayerUsesTheOriginalRandomStream()
        {
            var tracker = new Pawn_CallTracker();

            tracker.CallTrackerTick();

            Assert.That(Rand.State, Is.EqualTo(101));
            Assert.That(tracker.TraceSuppressed, Is.False);
        }
    }
}

// Minimal engine stand-ins let Harmony run the production patch without launching RimWorld.
namespace Multiplayer.Client
{
    internal static class Multiplayer
    {
        public static object? Client { get; set; }
        public static bool reloading;
        public static bool InInterface;
        public static bool ShouldSync => Client != null && InInterface;
    }
}

namespace Multiplayer.Client.Desyncs
{
    internal static class DeferredStackTracing
    {
        public static int ignoreTraces;
    }
}

namespace Verse
{
    internal sealed class Pawn_CallTracker
    {
        public readonly Pawn pawn = new();
        public int Calls { get; private set; }
        public bool ThrowOnTick { get; set; }
        public bool TraceSuppressed { get; private set; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void CallTrackerTick()
        {
            Calls++;
            Rand.Next();
            TraceSuppressed = Multiplayer.Client.Desyncs.DeferredStackTracing.ignoreTraces > 0;
            if (ThrowOnTick)
                throw new InvalidOperationException();
        }
    }

    internal sealed class Pawn : ThingWithComps
    {
        public RimWorld.Pawn_PlayerSettings playerSettings = new();
        public object? Caravan;
        public readonly Pawn_DrawTracker Drawer = new();
        public object? mindState = new();
        public RimWorld.Pawn_MeleeVerbs meleeVerbs = new();
        public Verb? RangedWeapon;
        public Verb? CurrentEffectiveVerb => RangedWeapon ?? meleeVerbs.TryGetMeleeVerb(null);
        public bool Hostile { get; init; }
        public readonly Verse.AI.Pawn_JobTracker jobs = new();
        public readonly Pawn_InventoryTracker inventory = new();
    }

    internal static class Gen
    {
        public static int HashCombineInt(int first, int second) => HashCode.Combine(first, second);
    }

    internal sealed class TickManager
    {
        public int TicksGame => 9432;
    }

    internal static class Find
    {
        public static RimWorld.ColonistBar ColonistBar { get; } = new();
        public static CameraDriver CameraDriver { [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] get; } = new();
        public static RimWorld.FactionManager FactionManager { get; } = new();
        public static TickManager TickManager { get; } = new();
        public static Map? CurrentMap { get; set; }
        public static List<Map> Maps { get; } = new();
        public static RimWorld.Planet.World? World { get; set; }
        public static RimWorld.Planet.WorldSelector WorldSelector => World!.UI!.selector!;
    }

    internal sealed class Map
    {
        public Map() => listerHaulables = new(this);
        public int Tile { get; init; }
        public readonly DesignationManager designationManager = new();
        public readonly MapPawns mapPawns = new();
        public readonly ListerThings listerThings = new();
        public readonly RimWorld.ListerHaulables listerHaulables;
    }

    internal sealed class MapPawns
    {
        public List<Pawn> Pawns { get; } = new();
        public IReadOnlyList<Pawn> AllPawnsSpawned => Pawns;
    }

    internal class Thing : IExposable
    {
        public RimWorld.Faction? Faction;
        public static bool allowDestroyNonDestroyable;
        public IntVec3 Position;
        public IntVec3 PositionHeld => Position;
        public int DrawPos { get; set; }
        public bool Spawned => Map != null && !Destroyed;
        public int thingIDNumber = 42;
        public int stackCount = 1;
        public bool Destroyed { get; init; }
        public bool Discarded { get; init; }
        public ThingDef def = new();
        public Map? Map { get; set; }
        public Map? MapHeld { get; set; }
        public int SpawnCount { get; private set; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public virtual void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            Map = map;
            SpawnCount++;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public virtual void ExposeData() { }
    }

    internal class ThingWithComps : Thing
    {
        public CompEquippable? Equippable { get; init; }
        public int ComponentTicks { get; private set; }
        public bool DespawnInBaseTick { get; init; }

        public T? GetComp<T>() where T : ThingComp => Equippable as T;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public virtual void Tick()
        {
            ComponentTicks++;
            if (DespawnInBaseTick)
                Map = null;
        }
    }

    internal sealed class Pawn_InventoryTracker
    {
        public readonly List<Thing> innerContainer = new();
    }

    internal sealed class CompEquippable : ThingComp { }

    internal class ThingComp
    {
        public Thing? parent;
    }

    internal static class Rand
    {
        private static readonly Stack<int> states = new();
        public static int State { get; set; }

        public static int Next() => ++State;
        public static int Int => Next();
        public static float Value => Next() % 101 / 100f;
        public static int Range(int min, int max) => min == max ? min : min + Next() % (max - min);

        public static void PushState(int seed)
        {
            states.Push(State);
            State = seed;
        }

        public static void PopState() => State = states.Pop();
    }
}
