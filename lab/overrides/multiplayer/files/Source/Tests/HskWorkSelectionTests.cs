using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using NUnit.Framework;
using RimWorld;
using Verse;
using FishScan = PerformanceFish.JobSystem.WorkGiver_DoBillPrepatches.TryFindBestIngredientsHelper_InnerDelegate_Patch;

namespace Multiplayer.Tests
{
    [NonParallelizable]
    internal sealed class HskWorkSelectionTests
    {
        private readonly Harmony harmony = new("hsk.tests.work-selection");

        [SetUp]
        public void Begin() => Client.Multiplayer.Client = new object();

        [TearDown]
        public void Reset()
        {
            harmony.UnpatchAll(harmony.Id);
            Client.Multiplayer.Client = null;
            Client.Multiplayer.InInterface = false;
            Scribe.mode = LoadSaveMode.Inactive;
            Scribe.Values.Clear();
        }

        [Test]
        public void NearbyAndAutomaticHaulingUseStablePrivateLists()
        {
            harmony.CreateClassProcessor(typeof(HskWorkSelection.NearbyStacks)).Patch();
            harmony.CreateClassProcessor(typeof(HskHaulCandidates.ModScanners)).Patch();
            var map = new Map();
            var a = new Thing { Map = map, thingIDNumber = 47254 };
            var b = new Thing { Map = map, thingIDNumber = 47257 };
            map.listerThings.Items.AddRange(new[] { b, a });
            var scan = new RegionProcessorClosestThingReachable();
            Assert.That(scan.RegionProcessor(map.listerThings, new(ThingRequestGroup.HaulableAlways)), Is.EqualTo(new[] { a, b }));
            Assert.That(map.listerThings.Items, Is.EqualTo(new[] { b, a }));
            Assert.That(new JobGiver_Haul().TryGiveJob(map), Is.EqualTo(new[] { a, b }));
            Client.Multiplayer.Client = null;
            Assert.That(scan.RegionProcessor(map.listerThings, new(ThingRequestGroup.HaulableAlways)), Is.SameAs(map.listerThings.Items));
        }

        [Test]
        public void BillsUseLiveFiltersAndDistanceBeforeIdButRespectMedicalOrder()
        {
            harmony.CreateClassProcessor(typeof(HskWorkSelection.LiveIngredients)).Patch();
            harmony.CreateClassProcessor(typeof(HskWorkSelection.IngredientOrder)).Patch();
            Assert.That(FishScan.ReplacementBody(false), Is.True);
            var far = new Thing { Position = new IntVec3(6), thingIDNumber = 1 };
            var log = new Thing { Position = new IntVec3(2), thingIDNumber = 47076 };
            var plank = new Thing { Position = new IntVec3(-2), thingIDNumber = 49081 };
            var ingredients = new List<Thing> { far, plank, log };
            WorkGiver_DoBill.TryFindBestBillIngredientsInSet(ingredients, default, true);
            Assert.That(ingredients[0], Is.SameAs(far));
            WorkGiver_DoBill.TryFindBestBillIngredientsInSet(ingredients, default, false);
            Assert.That(ingredients, Is.EqualTo(new[] { log, plank, far }));
            Client.Multiplayer.Client = null;
            Assert.That(FishScan.ReplacementBody(false), Is.False);
        }

        [Test]
        public void IngredientRetrySurvivesRejoinAndIgnoresInterfaceProbes()
        {
            harmony.CreateClassProcessor(typeof(HskWorkSelection.IngredientRetry)).Patch();
            harmony.CreateClassProcessor(typeof(HskWorkSelection.RetryCheckpoint)).Patch();
            var bill = new Bill();
            WorkGiver_DoBill.StartOrResumeBillJob(bill, 495562);
            Client.Multiplayer.InInterface = true;
            WorkGiver_DoBill.StartOrResumeBillJob(bill, 496000);
            Scribe.mode = LoadSaveMode.Saving;
            bill.ExposeData();
            Scribe.mode = LoadSaveMode.LoadingVars;
            var loaded = new Bill();
            loaded.ExposeData();
            Assert.That(loaded.nextTickToSearchForIngredients, Is.EqualTo(495562));
        }
    }
}

namespace Verse
{
    internal sealed class RegionProcessorClosestThingReachable
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public List<Thing> RegionProcessor(ListerThings list, ThingRequest request) => list.ThingsMatching(request);
    }
}

namespace RimWorld
{
    internal sealed class JobGiver_Haul
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public List<Thing> TryGiveJob(Map map) => map.listerHaulables.ThingsPotentiallyNeedingHauling();
    }

    internal sealed class Bill
    {
        public int nextTickToSearchForIngredients;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ExposeData() { }
    }

    internal static class WorkGiver_DoBill
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void StartOrResumeBillJob(Bill bill, int tick) => bill.nextTickToSearchForIngredients = tick;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void TryFindBestBillIngredientsInSet(List<Thing> availableThings, IntVec3 rootCell, bool alreadySorted) { }
    }
}

namespace PerformanceFish.JobSystem
{
    internal static class WorkGiver_DoBillPrepatches
    {
        internal static class TryFindBestIngredientsHelper_InnerDelegate_Patch
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            public static bool ReplacementBody(bool fallback) => HasNoFilters(fallback);
            private static bool HasNoFilters(bool fallback) => fallback;
        }
    }
}
