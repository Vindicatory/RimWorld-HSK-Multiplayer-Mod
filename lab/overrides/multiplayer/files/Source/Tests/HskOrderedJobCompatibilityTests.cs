using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using PerformanceOptimizer;
using PickUpAndHaul;
using Verse;
using Verse.AI;

namespace Multiplayer.Tests
{
    public class HskOrderedJobCompatibilityTests
    {
        private readonly Harmony harmony = new("hsk-lab.tests.ordered-jobs");

        [OneTimeSetUp]
        public void InstallPatches()
        {
            harmony.CreateClassProcessor(typeof(HskForbiddenCachePatch)).Patch();
            harmony.CreateClassProcessor(typeof(HskPickUpAndHaulJobAllocationPatch)).Patch();
            harmony.CreateClassProcessor(typeof(HskPooledInteractionJob)).Patch();
        }

        [OneTimeTearDown]
        public void RemovePatches() => harmony.UnpatchAll(harmony.Id);

        [SetUp]
        public void Reset()
        {
            Client.Multiplayer.Client = new object();
            Client.Multiplayer.reloading = false;
            Optimization_ForbidUtility_IsForbidden.checkCurrentToilEndOrFailIsRunning = false;
            JobMaker.NextId = 1;
            PawnUnloadChecker.HasHaul = false;
            PawnUnloadChecker.LastReservation = null;
            PawnUnloadChecker.Queued = null;
        }

        [TearDown]
        public void ResetSession()
        {
            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = false;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void JobFailureUsesLiveForbiddenStateOnPeersWithOppositeCachedValues(bool forbidden)
        {
            Optimization_ForbidUtility_IsForbidden.checkCurrentToilEndOrFailIsRunning = true;
            var host = Optimization_ForbidUtility_IsForbidden.CheckToil(forbidden, true);
            var client = Optimization_ForbidUtility_IsForbidden.CheckToil(forbidden, false);

            Assert.That(host, Is.EqualTo(forbidden));
            Assert.That(client, Is.EqualTo(forbidden));
        }

        [Test]
        public void ForbidCacheRemainsAvailableInSoloPlay()
        {
            Client.Multiplayer.Client = null;

            Assert.That(Optimization_ForbidUtility_IsForbidden.CheckToil(false, true), Is.True);
        }

        [Test]
        public void RecycledJobDoesNotCarryTheObeliskInteractionIndexIntoACorpseOrder()
        {
            var job = new Job(1, default) { interactableIndex = 1 };
            job.Clear();

            Assert.That(job.interactableIndex, Is.EqualTo(-1));
        }

        [Test]
        public void ForbidCacheIsBypassedDuringMultiplayerReload()
        {
            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = true;

            Assert.That(Optimization_ForbidUtility_IsForbidden.CheckToil(false, true), Is.False);
        }

        [Test]
        public void AClientOnlyUnloadProbeDoesNotSpendTheNextSharedJobId()
        {
            var pawn = new Pawn();
            PawnUnloadChecker.CheckIfPawnShouldUnloadInventory(pawn, false);

            Assert.That(JobMaker.NextId, Is.EqualTo(1));
            Assert.That(PawnUnloadChecker.Queued, Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NeededUnloadReservesAndQueuesTheSameJobWithOneId(bool forced)
        {
            PawnUnloadChecker.HasHaul = true;
            var pawn = new Pawn();
            PawnUnloadChecker.CheckIfPawnShouldUnloadInventory(pawn, forced);

            Assert.That(JobMaker.NextId, Is.EqualTo(2));
            Assert.That(PawnUnloadChecker.Queued, Is.Not.Null);
            Assert.That(PawnUnloadChecker.Queued!.Target.Pawn, Is.SameAs(pawn));
            Assert.That(PawnUnloadChecker.Queued, Is.SameAs(PawnUnloadChecker.LastReservation));
        }

        [Test]
        public void SoloUnloadProbeKeepsTheOriginalAllocationBehavior()
        {
            Client.Multiplayer.Client = null;
            PawnUnloadChecker.CheckIfPawnShouldUnloadInventory(new Pawn(), false);

            Assert.That(JobMaker.NextId, Is.EqualTo(2));
        }
    }
}

namespace PerformanceOptimizer
{
    internal static class Optimization_ForbidUtility_IsForbidden
    {
        public static bool checkCurrentToilEndOrFailIsRunning;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void CheckCurrentToilEndOrFailPrefix() => checkCurrentToilEndOrFailIsRunning = true;

        public static bool CheckToil(bool live, bool cached)
        {
            CheckCurrentToilEndOrFailPrefix();
            var result = checkCurrentToilEndOrFailIsRunning ? cached : live;
            checkCurrentToilEndOrFailIsRunning = false;
            return result;
        }
    }
}

namespace PickUpAndHaul
{
    internal static class PawnUnloadChecker
    {
        public static bool HasHaul;
        public static Job? LastReservation;
        public static Job? Queued;
        private static readonly JobDef UnloadYourHauledInventory = new();

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void CheckIfPawnShouldUnloadInventory(Pawn pawn, bool forced)
        {
            Job job = JobMaker.MakeJob(UnloadYourHauledInventory, pawn);
            if (!HasHaul)
                return;
            if ((forced && Reserve(job)) || Reserve(job))
                Queued = job;
        }

        private static bool Reserve(Job job)
        {
            LastReservation = job;
            return job.Id > 0;
        }
    }
}

namespace Verse.AI
{
    internal sealed record Job(int Id, LocalTargetInfo Target)
    {
        public JobDef? def;
        public Verb? verbToUse;
        public LocalTargetInfo targetA => Target;
        public int interactableIndex = -1;
        public LocalTargetInfo targetB;
        public LocalTargetInfo targetC;
        public ThingDef? plantDefToSow;
        public RecipeDef? RecipeDef { get; init; }
        public List<ThingCountClass>? placedThings;
        public LocalTargetInfo GetTarget(TargetIndex target) => target == TargetIndex.B ? targetB : Target;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Clear() => targetB = default;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ExposeData()
        {
            Scribe_References.Look(ref verbToUse, "verbToUse");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
                def = new JobDef { defName = Scribe.loader.curXmlParent?["def"]?.InnerText };
        }
    }
}

namespace Verse
{
    internal sealed class JobDef
    {
        public string? defName;
    }

    internal static class JobMaker
    {
        public static int NextId;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Job MakeJob(JobDef def, LocalTargetInfo target) => new(NextId++, target);
    }

    internal static class Log
    {
        public static void Message(string message) { }
        public static void Warning(string message) => throw new InvalidOperationException(message);
    }
}
