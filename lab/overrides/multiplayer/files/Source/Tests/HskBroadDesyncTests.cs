using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client;
using Multiplayer.Client.Patches;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace Multiplayer.Tests
{
    public class HskBroadDesyncTests
    {
        [Test]
        public void WorkCellsAndHaulingLanesCannotOverlapPreviouslyReservedFootprints()
        {
            var plan = new HskFixtureFootprint<int>((cell, _) => cell >= 0);
            Assert.That(plan.TryReserve(new[] { 1, 2, 3 }), Is.True);
            Assert.That(plan.TryReserve(new[] { 3, 4, 5 }), Is.False);
            Assert.That(plan.TryReserve(new[] { 4, 5, -1 }), Is.False);
            Assert.That(plan.TryReserve(new[] { 4, 5, 6 }), Is.True);
            Assert.That(plan.TryReserve(new[] { 6, 7 }), Is.False);
            Assert.That(plan.TryReserve(new[] { 7, 8 }), Is.True);
        }

        [Test]
        public void FixturePreparationTouchesOnlyEntirelyAcceptedFootprints()
        {
            var prepared = new List<int>();
            var plan = new HskFixtureFootprint<int>((cell, _) => cell != 3, (cell, _) => prepared.Add(cell));

            Assert.That(plan.TryReserve(new[] { 1, 2, 3 }), Is.False);
            Assert.That(prepared, Is.Empty);
            Assert.That(plan.TryReserve(new[] { 2, 1, 2 }), Is.True);
            Assert.That(plan.TryReserve(new[] { 4, 1 }), Is.False);
            Assert.That(prepared, Is.EqualTo(new[] { 2, 1 }));
        }

        [Test]
        public void MixedFixtureKeepsItsCropCellsOnSoilAndOnlyPreparesAcceptedSites()
        {
            var prepared = new Dictionary<int, HskFixtureSurface>();
            var plan = new HskFixtureFootprint<int>((cell, surface) => cell != 3 || surface == HskFixtureSurface.Concrete,
                (cell, surface) => prepared.Add(cell, surface));
            Assert.That(plan.TryReserve(new[] { (1, HskFixtureSurface.Concrete), (3, HskFixtureSurface.Soil) }), Is.False);
            Assert.That(plan.TryReserve(new[] { (1, HskFixtureSurface.Concrete), (1, HskFixtureSurface.Soil) }), Is.False);
            Assert.That(prepared, Is.Empty);

            Assert.That(plan.TryReserve(new[] { (1, HskFixtureSurface.Concrete), (2, HskFixtureSurface.Soil) }), Is.True);
            Assert.That(plan.TryReserve(new[] { 2 }), Is.False);
            Assert.That(prepared, Is.EqualTo(new Dictionary<int, HskFixtureSurface>
            {
                [1] = HskFixtureSurface.Concrete,
                [2] = HskFixtureSurface.Soil,
            }));
        }

        [Test]
        public void JumpTargetMustRemainTheDestinationOfTheNativeOrder()
        {
            int Find(int[] candidates) => HskFixtureFootprint<int>.FindJumpTarget(candidates, cell => cell > 0,
                cell => cell == 4 ? 3 : cell, -1);
            Assert.That(Find(new[] { 0, 4, 8 }), Is.EqualTo(8));
            Assert.That(Find(new[] { 0, 4 }), Is.EqualTo(-1));
        }

        [Test]
        public void BuildingPriorityIncludesTheRoomAndWorkerSpace()
        {
            Assert.That(HskFixtureFootprint<int>.BuildingArea(4, 2, needsRoom: false), Is.EqualTo(9));
            Assert.That(HskFixtureFootprint<int>.BuildingArea(1, 2, needsRoom: true), Is.EqualTo(30));
        }

        [Test]
        public void TurretTargetSelectionPrefersTheLongLaneAndRetainsSafeCloserTargets()
        {
            var distances = new[] { 9, 16, 36, 100, 121 };
            Assert.That(HskFixtureFootprint<int>.BurstTargets(distances, distance => distance),
                Is.EqualTo(new[] { 100, 121, 16, 36 }));
            Assert.That(HskFixtureFootprint<int>.BurstTargets(distances, distance => distance, distance => distance == 36),
                Is.EqualTo(new[] { 36, 100, 121, 16 }));
        }

        [Test]
        public void ReservesTheTurretAndFirstUnblockedLaneBeforeOtherFixtures()
        {
            var prepared = new List<int>();
            var plan = new HskFixtureFootprint<int>((cell, _) => cell != 8, (cell, _) => prepared.Add(cell));
            int[] Lane(int target) => target == 9 ? new[] { 7, 8, 9 } : new[] { 3, 4, 5 };

            Assert.That(plan.TryReserveFirstRoute(new[] { 1, 2 }, new[] { 9, 5 }, Lane, _ => Array.Empty<int>(), -1, out int target), Is.True);
            Assert.That(target, Is.EqualTo(5));
            Assert.That(prepared, Is.EqualTo(new[] { 1, 2, 3, 4, 5 }));
            Assert.That(plan.TryReserve(new[] { 4, 6 }), Is.False);
            Assert.That(plan.TryReserve(new[] { 6, 7 }), Is.True);
        }

        [Test]
        public void FiringLaneCanCrossUnpavableGroundAndLeavesItsSafetyMarginUntouched()
        {
            var prepared = new List<(int, HskFixtureSurface)>();
            var plan = new HskFixtureFootprint<int>((cell, surface) => cell == 1 ||
                cell == 2 && surface == HskFixtureSurface.FiringLine ||
                cell == 3 && surface == HskFixtureSurface.SafetyMargin,
                (cell, surface) => prepared.Add((cell, surface)));
            int[] Path(int target) => new[] { 1, target };
            int[] Margin(int cell) => new[] { cell, 3 };

            Assert.That(plan.TryReserveFirstRoute(new[] { 1 }, new[] { 8 }, Path, Margin, -1, out int missing), Is.False);
            Assert.That(missing, Is.EqualTo(-1));
            Assert.That(prepared, Is.Empty);
            Assert.That(plan.TryReserveFirstRoute(new[] { 1 }, new[] { 8, 2 }, Path, Margin, -1, out int target), Is.True);
            Assert.That(target, Is.EqualTo(2));
            Assert.That(prepared, Is.EqualTo(new[] { (1, HskFixtureSurface.Concrete), (2, HskFixtureSurface.FiringLine) }));
            Assert.That(plan.TryReserve(new[] { 3 }, HskFixtureSurface.SafetyMargin), Is.False);
        }

        [TestCase(25f, 100)]
        [TestCase(8f, -1)]
        public void ApparelTargetSearchUsesTheFullVerbRange(float range, int expected)
        {
            var distances = new[] { 4, 9, 49, 100, 121 };
            int found = HskFixtureFootprint<int>.FindApparelTarget(distances, range,
                distance => distance, distance => distance == 4 || distance >= 100, -1);
            Assert.That(found, Is.EqualTo(expected));
        }

        [Test]
        public void CampSearchCrossesTheSettlementExclusionRingAndChoosesTheLowestNearestTile()
        {
            var graph = new Dictionary<int, int[]> { [0] = new[] { 2, 1 }, [1] = new[] { 0, 5 }, [2] = new[] { 0, 4 } };
            IEnumerable<int> Neighbors(int tile) => graph.GetValueOrDefault(tile) ?? Array.Empty<int>();
            bool CanCamp(int tile) => tile >= 4;

            Assert.That(HskFixtureFootprint<int>.FindCampTile(0, 1, Neighbors, CanCamp), Is.EqualTo(-1));
            Assert.That(HskFixtureFootprint<int>.FindCampTile(0, 2, Neighbors, CanCamp), Is.EqualTo(4));
        }

        [TestCase(1, 1, 5f, 3f, 10f)]
        [TestCase(3, 4, 1f, 2f, 8f)]
        public void FixturePlacementAccountsForBothSkyfallerDimensions(int width, int height,
            float drawnWidth, float drawnHeight, float radius) =>
            Assert.That(HskFixtureFootprint<int>.ImpactRadius(width, height, drawnWidth, drawnHeight), Is.EqualTo(radius));

        [Test]
        public void LandingRequiresThreeSpawnedColonistsAndAQuietMapWindow()
        {
            var landing = new HskFixtureLanding(2);
            Assert.That(landing.Observe(400, 2, 0), Is.EqualTo(HskFixtureLanding.State.Waiting));
            Assert.That(landing.Observe(500, 3, 1), Is.EqualTo(HskFixtureLanding.State.Waiting));
            Assert.That(landing.Observe(510, 3, 0), Is.EqualTo(HskFixtureLanding.State.Waiting));
            Assert.That(landing.Observe(605, 3, 1), Is.EqualTo(HskFixtureLanding.State.Waiting));
            Assert.That(landing.Observe(620, 3, 0), Is.EqualTo(HskFixtureLanding.State.Waiting));
            Assert.That(landing.Observe(739, 3, 0), Is.EqualTo(HskFixtureLanding.State.Waiting));
            Assert.That(landing.Observe(740, 3, 0), Is.EqualTo(HskFixtureLanding.State.Ready));
        }

        [Test]
        public void LandingTimesOutIfTheThirdColonistNeverSpawns()
        {
            var landing = new HskFixtureLanding(25);
            Assert.That(landing.Observe(3624, 2, 0), Is.EqualTo(HskFixtureLanding.State.Waiting));
            Assert.That(landing.Observe(3625, 2, 0), Is.EqualTo(HskFixtureLanding.State.Timeout));
        }

        [Test]
        public void DifferentInsertionOrderProducesTheSameCandidatesAndLeavesTheSourceIntact()
        {
            var first = new List<int> { 48, 10, 29, 10 };
            var second = new List<int> { 10, 29, 10, 48 };
            var ordered = HskDeterministicCandidates.Snapshot(first, id => id);
            Assert.That(ordered, Is.EqualTo(HskDeterministicCandidates.Snapshot(second, id => id)));
            Assert.That(ordered, Is.EqualTo(new[] { 10, 10, 29, 48 }));
            Assert.That(first, Is.EqualTo(new[] { 48, 10, 29, 10 }));
        }

        [Test]
        public void ColonyAndOtherAreaClearsDestroyTheSameThingsInTheSameOrder()
        {
            var harmony = new Harmony("hsk-lab.tests.area-clear");
            harmony.CreateClassProcessor(typeof(HskClearAreaOrder)).Patch();
            var first = new[] { new Thing { thingIDNumber = 48 }, new Thing { thingIDNumber = 10 } };
            var second = first.Reverse();
            try
            {
                Client.Multiplayer.Client = new object();
                Assert.That(GenDebug.ClearArea(first), Is.EqualTo(new[] { 10, 48 }));
                Assert.That(GenDebug.ClearArea(second), Is.EqualTo(new[] { 10, 48 }));
                Assert.That(first.Select(thing => thing.thingIDNumber), Is.EqualTo(new[] { 48, 10 }));
                Client.Multiplayer.Client = null;
                Assert.That(GenDebug.ClearArea(first), Is.EqualTo(new[] { 48, 10 }));
            }
            finally
            {
                Client.Multiplayer.Client = null;
                harmony.UnpatchAll(harmony.Id);
            }
        }

        [Test]
        public void SuspendingAnAlreadyEndedJobDoesNotRunCleanupButAnActiveJobDoes()
        {
            var harmony = new Harmony("hsk-lab.tests.suspend-current-job");
            harmony.CreateClassProcessor(typeof(HskSuspendCurrentJob)).Patch();
            try
            {
                var tracker = new Pawn_JobTracker();
                Assert.DoesNotThrow(tracker.SuspendCurrentJob);
                Assert.That(tracker.Suspended, Is.False);
                tracker.curJob = new Job(1, default);
                tracker.SuspendCurrentJob();
                Assert.That(tracker.Suspended, Is.True);
            }
            finally
            {
                harmony.UnpatchAll(harmony.Id);
            }
        }

        [Test]
        public void OpeningADialogWhileWorldUiReloadsOnlyNotifiesAnAvailableSelector()
        {
            var harmony = new Harmony("hsk-lab.tests.world-dialog-open");
            harmony.CreateClassProcessor(typeof(HskWorldDialogOpen)).Patch();
            try
            {
                var window = new Window();
                Find.World = new World();
                Assert.DoesNotThrow(window.PreOpen);
                var selector = new WorldSelector();
                Find.World.UI = new RimWorld.Planet.WorldInterface { selector = selector };
                window.PreOpen();
                Assert.That(window.Opens, Is.EqualTo(2));
                Assert.That(selector.Notifications, Is.EqualTo(1));
            }
            finally
            {
                Find.World = null;
                harmony.UnpatchAll(harmony.Id);
            }
        }

        [Test]
        public void DebugColonySetupHandlesMissingStockpilesAndRestoresFlagsOnFailure()
        {
            var harmony = new Harmony("hsk-lab.tests.colony-debug-safety");
            harmony.CreateClassProcessor(typeof(HskColonyDebugSafety)).Patch();
            try
            {
                DebugSettings.godMode = false;
                Thing.allowDestroyNonDestroyable = false;
                WhileYoureUp.Mod.Pile = null;
                WhileYoureUp.Mod.Brush = new Designator { Accept = false };
                Assert.DoesNotThrow(WhileYoureUp.Mod.MakeColonyWyu);
                Assert.That(WhileYoureUp.Mod.Brush.Writes, Is.Zero);
                Assert.That(DebugSettings.godMode, Is.False);
                Assert.That(Thing.allowDestroyNonDestroyable, Is.False);

                var pile = new Zone_Stockpile();
                WhileYoureUp.Mod.Pile = pile;
                WhileYoureUp.Mod.Brush.Accept = true;
                WhileYoureUp.Mod.Throw = true;
                Assert.Throws<InvalidOperationException>(WhileYoureUp.Mod.MakeColonyWyu);
                Assert.That(pile.settings.Priority, Is.EqualTo(StoragePriority.Preferred));
                Assert.That(WhileYoureUp.Mod.Brush.Writes, Is.EqualTo(1));
                Assert.That(DebugSettings.godMode, Is.False);
                Assert.That(Thing.allowDestroyNonDestroyable, Is.False);
            }
            finally
            {
                WhileYoureUp.Mod.Throw = false;
                harmony.UnpatchAll(harmony.Id);
            }
        }
    }

}

namespace RimWorld.Planet
{
    internal sealed class World { public WorldInterface? UI { get; set; } }
    internal sealed class WorldInterface { public WorldSelector? selector; }
    internal sealed class WorldSelector
    {
        public int Notifications;
        public void Notify_DialogOpened() => Notifications++;
    }
}

namespace Verse
{
    internal static class GenDebug
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int[] ClearArea(IEnumerable<Thing> things)
        {
            var destroyed = new List<int>();
            foreach (var thing in things.ToList())
                destroyed.Add(thing.thingIDNumber);
            return destroyed.ToArray();
        }
    }

    internal class Zone { }
    internal readonly struct AcceptanceReport(bool accepted) { public bool Accepted => accepted; }
    internal class Designator
    {
        public bool Accept;
        public int Writes;
        public AcceptanceReport CanDesignateCell(IntVec3 cell) => new(Accept);
        public void DesignateMultiCell(IEnumerable<IntVec3> cells) => Writes += cells.Count();
    }

    internal sealed class Window
    {
        public int Opens;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void PreOpen()
        {
            Opens++;
            if (Find.World != null)
                Find.WorldSelector.Notify_DialogOpened();
        }
    }
}

namespace RimWorld
{
    internal enum StoragePriority { Preferred = 2 }
    internal sealed class StorageSettings { public StoragePriority Priority { get; set; } }
    internal sealed class Zone_Stockpile : Zone { public StorageSettings settings = new(); }
}

namespace WhileYoureUp
{
    internal static class Mod
    {
        public static Verse.Zone? Pile;
        public static Verse.Designator Brush = new();
        public static bool Throw;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void MakeColonyWyu()
        {
            DebugSettings.godMode = true;
            Thing.allowDestroyNonDestroyable = true;
            Brush.DesignateMultiCell(new[] { default(IntVec3) });
            ((Zone_Stockpile)Pile!).settings.Priority = StoragePriority.Preferred;
            if (Throw) throw new InvalidOperationException();
            DebugSettings.godMode = false;
            Thing.allowDestroyNonDestroyable = false;
        }
    }
}

namespace Verse.AI
{
    internal sealed class Pawn_JobTracker
    {
        internal Job? curJob;
        internal bool Suspended;
        internal JobCondition? Ended;

        public void EndCurrentJob(JobCondition condition)
        {
            Ended = condition;
            curJob = null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void SuspendCurrentJob()
        {
            if (curJob == null)
                throw new NullReferenceException();
            Suspended = true;
        }
    }
}
