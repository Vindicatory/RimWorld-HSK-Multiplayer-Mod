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
            harmony.CreateClassProcessor(typeof(HskPawnCompatibility.WorkbenchOriginMap)).Patch();
        }

        [OneTimeTearDown]
        public void Unpatch() => harmony.UnpatchAll(harmony.Id);

        [TearDown]
        public void Reset()
        {
            Scribe.mode = LoadSaveMode.Inactive;
            Scribe_References.Reset();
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
    }
}

namespace SimpleSidearms.rimworld
{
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
        internal static Map? SavedMap;
        private static bool registered;

        internal static void Reset() => (SavedMap, registered) = (null, false);

        public static void Look(ref Map? map, string label)
        {
            if (label != "OriginMap") throw new ArgumentException(nameof(label));
            if (Scribe.mode == LoadSaveMode.LoadingVars) registered = true;
            if (Scribe.mode == LoadSaveMode.ResolvingCrossRefs)
            {
                if (!registered) throw new InvalidOperationException("Missing registered reference.");
                map = SavedMap;
            }
        }
    }
}
