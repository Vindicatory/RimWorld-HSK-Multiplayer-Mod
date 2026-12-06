using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using Verse;
using Verse.AI;

namespace Multiplayer.Tests
{
    public class HskSeedSowingTests
    {
        [TestCase("working", true)]
        [TestCase("missing", false)]
        [TestCase("despawned", false)]
        [TestCase("different-map", false)]
        [TestCase("destroyed", false)]
        public void SowingOnlyConsumesSeedForALivePlantOnTheActorsMap(string state, bool shouldSow)
        {
            var harmony = new Harmony("hsk.tests.seed-sowing");
            try
            {
                harmony.CreateClassProcessor(typeof(HskSeedSowing)).Patch();
                var map = new Map();
                var pawn = new Pawn { Map = map };
                var job = new Job(1, default);
                if (state != "missing")
                    job.targetC = new LocalTargetInfo(new RimWorld.Plant
                    {
                        Map = state == "despawned" ? null : state == "different-map" ? new Map() : map,
                        Destroyed = state == "destroyed",
                    });
                pawn.jobs.curJob = job;
                var driver = new SeedsPlease.JobDriver_PlantSowWithSeeds();

                driver.CreateToil(pawn).tickAction();

                Assert.That(driver.SeedsConsumed, Is.EqualTo(shouldSow ? 1 : 0));
                Assert.That(pawn.jobs.Ended, Is.EqualTo(shouldSow ? null : (JobCondition?)JobCondition.Incompletable));
                if (!shouldSow)
                    Assert.That(job.targetC.Thing, Is.Null);
            }
            finally
            {
                harmony.UnpatchAll(harmony.Id);
            }
        }
    }
}

namespace RimWorld
{
    internal sealed class Plant : Thing { }
}

namespace SeedsPlease
{
    internal sealed class JobDriver_PlantSowWithSeeds
    {
        public int SeedsConsumed;

        internal Toil CreateToil(Pawn pawn)
        {
            var toil = SowSeedToil();
            toil.actor = pawn;
            return toil;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private Toil SowSeedToil() => new() { tickAction = () => SeedsConsumed++ };
    }
}
