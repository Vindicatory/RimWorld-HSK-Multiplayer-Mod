using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using Verse;

namespace Multiplayer.Tests
{
    public class HskPawnCompatibilityTests
    {
        private readonly Harmony harmony = new("hsk-lab.tests.pawn-compatibility");

        [OneTimeSetUp]
        public void Patch()
        {
            harmony.CreateClassProcessor(typeof(HskPawnCompatibility.SidearmsGizmo)).Patch();
            harmony.CreateClassProcessor(typeof(HskPawnCompatibility.SidearmsMemory)).Patch();
            harmony.CreateClassProcessor(typeof(HskPawnCompatibility.SidearmsWeaponOrder)).Patch();
            harmony.CreateClassProcessor(typeof(HskPawnCompatibility.WorkbenchOriginMap)).Patch();
        }

        [OneTimeTearDown]
        public void Unpatch() => harmony.UnpatchAll(harmony.Id);

        [TearDown]
        public void Reset()
        {
            Scribe.mode = LoadSaveMode.Inactive;
            Scribe_References.Reset();
            Client.Multiplayer.Client = null;
            Client.Multiplayer.InInterface = false;
            Client.Multiplayer.reloading = false;
        }

        [Test]
        public void DrawingSidearmsOnOnlyOnePeerCannotReconcileItsSavedPreferences()
        {
            var pawn = new Pawn();
            var memory = SimpleSidearms.rimworld.CompSidearmMemory.Component;
            memory.Reconciliations = 0;
            Client.Multiplayer.Client = new object();
            Client.Multiplayer.InInterface = true;
            Assert.That(SimpleSidearms.rimworld.CompSidearmMemory.GetMemoryCompForPawn(pawn), Is.SameAs(memory));
            Assert.That(memory.Reconciliations, Is.Zero);
            Client.Multiplayer.InInterface = false;
            Assert.That(SimpleSidearms.rimworld.CompSidearmMemory.GetMemoryCompForPawn(pawn), Is.SameAs(memory));
            Assert.That(memory.Reconciliations, Is.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SidearmCandidatesKeepEquippedPriorityAndIgnoreInventoryInsertionOrder(bool reload)
        {
            var pawn = new Pawn();
            var first = new ThingWithComps { thingIDNumber = 21 };
            var second = new ThingWithComps { thingIDNumber = 22 };
            pawn.inventory.innerContainer.AddRange(new[] { first, second });
            Client.Multiplayer.reloading = reload;
            Client.Multiplayer.Client = reload ? null : new object();
            var equipped = PeteTimesSix.SimpleSidearms.Extensions.Equipped;
            var expected = new[] { equipped, first, second };
            List<ThingWithComps> Read() => PeteTimesSix.SimpleSidearms.Extensions.GetCarriedWeapons(pawn, true, false);
            Assert.That(Read(), Is.EqualTo(expected));
            pawn.inventory.innerContainer.Reverse();
            Assert.That(Read(), Is.EqualTo(expected));
            Assert.That(pawn.inventory.innerContainer, Is.EqualTo(new[] { second, first }));
            Client.Multiplayer.InInterface = true;
            Client.Multiplayer.reloading = false;
            Assert.That(Read(), Is.EqualTo(new[] { equipped, second, first }));
        }

        [Test]
        public void SidearmsGizmoFallsBackToItsPawnWhenSelectionHistoryOnlyContainsBuildings()
        {
            var owner = new Pawn();
            var selection = new Dictionary<object, float> { [new Thing()] = 1f, [new Thing()] = 2f };

            var gizmo = new SimpleSidearms.rimworld.Gizmo_SidearmsList(owner, Array.Empty<ThingWithComps>(), selection);
            Assert.That(gizmo.Owner, Is.SameAs(owner));

            var selected = new Pawn();
            selection.Add(selected, 3f);
            gizmo = new SimpleSidearms.rimworld.Gizmo_SidearmsList(owner, Array.Empty<ThingWithComps>(), selection);
            Assert.That(gizmo.Owner, Is.SameAs(selected));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OriginMapLoadsBeforePawnFactionResolutionEvenWhenOldSaveHasNoReference(bool hasData)
        {
            var comp = new ImprovedWorkbenches.CompPawnOriginalMap();
            var source = hasData ? new Map() : null;
            Scribe_References.SavedMap = source;

            Scribe.mode = LoadSaveMode.LoadingVars;
            comp.PostExposeData();
            comp.IsPlayer = true;
            Scribe.mode = LoadSaveMode.ResolvingCrossRefs;
            comp.PostExposeData();

            Assert.That(comp.OriginMap, Is.SameAs(source));
            Scribe.mode = LoadSaveMode.Saving;
            comp.PostExposeData();
            Assert.That(comp.OriginalSaveCalls, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OriginMapSaveKeepsOnlyLoadedMapsInMultiplayer(bool loaded)
        {
            var map = new Map();
            var comp = new ImprovedWorkbenches.CompPawnOriginalMap { OriginMap = map, IsPlayer = true };
            if (loaded) Find.Maps.Add(map);
            try
            {
                Client.Multiplayer.Client = new object();
                Scribe.mode = LoadSaveMode.Saving;
                comp.PostExposeData();
                Assert.That(Scribe_References.SavedMap, Is.SameAs(loaded ? map : null));
                Assert.That(comp.OriginMap, Is.SameAs(map));
            }
            finally { Find.Maps.Remove(map); }
        }
    }
}

namespace SimpleSidearms.rimworld
{
    internal sealed class CompSidearmMemory
    {
        internal static readonly CompSidearmMemory Component = new();
        internal int Reconciliations;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static T? TryGetComp<T>(Pawn pawn) where T : class => Component as T;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static CompSidearmMemory? GetMemoryCompForPawn(Pawn pawn, bool fillExisting = true)
        {
            var memory = TryGetComp<CompSidearmMemory>(pawn);
            if (memory != null) memory.Reconciliations++;
            return memory;
        }
    }

    internal sealed class Gizmo_SidearmsList
    {
        public object Owner { get; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public Gizmo_SidearmsList(Pawn pawn, IEnumerable<ThingWithComps> weapons, Dictionary<object, float> selection)
        {
            Owner = selection.Count < 2 ? pawn : selection.Where(pair => pair.Key is Pawn).First().Key;
        }
    }
}

namespace PeteTimesSix.SimpleSidearms
{
    internal static class Extensions
    {
        internal static readonly ThingWithComps Equipped = new() { thingIDNumber = 96 };

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static List<ThingWithComps> GetCarriedWeapons(Pawn pawn, bool includeEquipped, bool includeTools)
            => new[] { Equipped }.Concat(pawn.inventory.innerContainer.Cast<ThingWithComps>()).ToList();
    }
}

namespace ImprovedWorkbenches
{
    internal sealed class CompPawnOriginalMap
    {
        public Map? OriginMap;
        public bool IsPlayer;
        public int OriginalSaveCalls;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void PostExposeData()
        {
            if (!IsPlayer) return;
            if (Scribe.mode == LoadSaveMode.Saving) OriginalSaveCalls++;
            Scribe_References.Look(ref OriginMap, "OriginMap");
        }
    }
}

namespace Verse
{
    internal static class Scribe_References
    {
        internal static object? SavedVerb;
        internal static bool RegisteredVerb;
        public static void Look<T>(ref T? verb, string label, bool saveDestroyedThings = false) where T : class
        {
            if (label == "hskCeLaserLauncher")
            {
                if (Scribe.mode == LoadSaveMode.Saving && verb != null) Scribe.Values[label] = verb;
                if (Scribe.mode == LoadSaveMode.ResolvingCrossRefs)
                    verb = Scribe.Values.GetValueOrDefault(label) as T;
                return;
            }
            if (label != "verbToUse") throw new ArgumentException(nameof(label));
            if (Scribe.mode == LoadSaveMode.Saving) SavedVerb = verb;
            if (Scribe.mode == LoadSaveMode.LoadingVars) RegisteredVerb = true;
            if (Scribe.mode == LoadSaveMode.ResolvingCrossRefs)
            {
                if (!RegisteredVerb) throw new InvalidOperationException("Missing registered verb.");
                verb = SavedVerb as T;
            }
        }

        internal static Map? SavedMap;
        private static bool registered;

        internal static void Reset() => (SavedMap, registered) = (null, false);

        public static void Look(ref Map? map, string label)
        {
            if (label != "OriginMap") throw new ArgumentException(nameof(label));
            if (Scribe.mode == LoadSaveMode.Saving) SavedMap = map;
            if (Scribe.mode == LoadSaveMode.LoadingVars) registered = true;
            if (Scribe.mode == LoadSaveMode.ResolvingCrossRefs)
            {
                if (!registered) throw new InvalidOperationException("Missing registered reference.");
                map = SavedMap;
            }
        }
    }
}
