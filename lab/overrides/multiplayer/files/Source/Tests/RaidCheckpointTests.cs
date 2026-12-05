using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Desyncs;
using Multiplayer.Client.Patches;
using NUnit.Framework;
using RimWorld;
using Verse;

namespace Multiplayer.Tests
{
    public class RaidCheckpointTests
    {
        [Test]
        public void TraceDistinguishesEarlierIdDivergenceWithMatchingStackAndRng()
        {
            Assert.That(ThingIdTrace.Hash(44, 30863, 31000), Is.Not.EqualTo(ThingIdTrace.Hash(44, 30864, 31000)));
            Assert.That(ThingIdTrace.Hash(44, 0, 30863), Is.Not.EqualTo(ThingIdTrace.Hash(44, 0, 30864)));
            Assert.That(ThingIdTrace.Hash(44, -2, 31000), Is.EqualTo(ThingIdTrace.Hash(44, -8, 31000)));
        }

        [Test]
        public void EndJobSurvivesABusyOpinion()
        {
            var history = new HskJobTraceBuffer();
            history.Add(16925, 28157, "tick=16925 end pawn=28157 failed");
            for (int i = 0; i <= HskJobTraceBuffer.Capacity; i++)
                history.Add(16948, i, "tick sample");
            Assert.That(history.Format(16925, 28157), Does.Contain("failed"));
        }

        [Test]
        public void ToilRoundTripUsesOwnerAndIndexEvenWithDuplicateDisplayNames()
        {
            var graph = new List<string> { new string('a', 1), new string('a', 1) };
            List<string> Graph(int id) => id == 42 ? graph : null;
            Assert.That(SkyRaidToilReference.Resolve(SkyRaidToilReference.Encode(42, 1), Graph, null), Is.SameAs(graph[1]));
            Assert.That(SkyRaidToilReference.Resolve("41/1", Graph, graph), Is.Null);
            Assert.That(SkyRaidToilReference.Resolve("42/2", Graph, graph), Is.Null);
            Assert.That(SkyRaidToilReference.Resolve("a", Graph, graph), Is.Null);
            Assert.That(SkyRaidToilReference.Resolve("a", Graph, new List<string> { graph[0] }), Is.SameAs(graph[0]));
        }

        [Test]
        public void ReloadKeepsFireTimersAndSkipsRoomAndRandomQueries()
        {
            var harmony = new Harmony("hsk-lab.tests.fire-checkpoint");
            try
            {
                harmony.CreateClassProcessor(typeof(HskFireCheckpoint.Spawn)).Patch();
                harmony.CreateClassProcessor(typeof(HskFireCheckpoint.Timers)).Patch();
                Client.Multiplayer.reloading = true;
                Scribe.Values.Clear();
                var fire = new Fire();
                fire.SpawnSetup(new Map(), false);
                Assert.That(fire.IntervalQueries, Is.EqualTo(1));
                fire.ticksSinceSpread = 37;
                fire.ticksUntilSmoke = 19;
                Scribe.mode = LoadSaveMode.Saving;
                fire.ExposeData();
                var loaded = new Fire();
                Scribe.mode = LoadSaveMode.LoadingVars;
                loaded.ExposeData();
                int state = Rand.State;
                loaded.SpawnSetup(new Map(), true);
                Assert.That((loaded.Spawns, loaded.IntervalQueries, loaded.ticksSinceSpread, loaded.ticksUntilSmoke, Rand.State),
                    Is.EqualTo((1, 0, 37, 19, state)));
                Scribe.Values.Clear();
                loaded.ExposeData();
                Assert.That((loaded.ticksSinceSpread, loaded.ticksUntilSmoke), Is.EqualTo((0, 0)));
            }
            finally
            {
                Client.Multiplayer.reloading = false;
                Scribe.mode = LoadSaveMode.Inactive;
                Scribe.Values.Clear();
                harmony.UnpatchAll(harmony.Id);
            }
        }
    }
}

namespace RimWorld
{
    internal sealed class Fire
    {
        public int ticksSinceSpread, ticksUntilSmoke, IntervalQueries, Spawns;
        private float SpreadInterval { [MethodImpl(MethodImplOptions.NoInlining)] get { IntervalQueries++; return 150; } }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ExposeData() { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            Spawns++;
            ticksSinceSpread = (int)(SpreadInterval * Rand.Value);
        }
    }
}
