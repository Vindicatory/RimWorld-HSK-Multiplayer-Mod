using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using Verse;

namespace Multiplayer.Tests
{
    public class HskRecordedFullSetupTests
    {
        private readonly Harmony harmony = new("hsk-lab.tests.full-setup");

        [OneTimeSetUp]
        public void Install()
        {
            harmony.CreateClassProcessor(typeof(HskDiseaseRandom)).Patch();
            harmony.CreateClassProcessor(typeof(HskSkynetCorpseMap)).Patch();
        }

        [OneTimeTearDown]
        public void Uninstall() => harmony.UnpatchAll(harmony.Id);

        [SetUp]
        [TearDown]
        public void Reset()
        {
            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = false;
            Find.CurrentMap = null;
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public void DiseaseDropAndInfectionDrawsUseTheSharedGameSeed(bool connected, bool reloading)
        {
            Client.Multiplayer.Client = connected ? new object() : null;
            Client.Multiplayer.reloading = reloading;
            Rand.State = 100;
            var giver = new CommunicableDiseases.HediffGiver_CommunicateDisease();

            Assert.That(giver.TryDropGerms(), Is.EqualTo(new Random(101).NextDouble()));
            Assert.That(giver.TryInfectPawn(), Is.EqualTo(new Random(102).NextDouble()));
            Assert.That(Rand.State, Is.EqualTo(102));
        }

        [Test]
        public void CorpseTickAndAgentCreationIgnoreTheViewedMapInMultiplayer()
        {
            Find.CurrentMap = new Map();
            var map = new Map();
            var comp = new Skynet.SkynetCorpseComp { parent = new Thing { MapHeld = map } };
            Assert.That(comp.CompTick(), Is.SameAs(Find.CurrentMap));
            Assert.That(comp.CreateAgent(null, map, null), Is.SameAs(Find.CurrentMap));

            Client.Multiplayer.Client = new object();
            Assert.That(comp.CompTick(), Is.SameAs(map));
            Assert.That(comp.CreateAgent(null, map, null), Is.SameAs(map));
        }
    }
}

namespace CommunicableDiseases
{
    internal sealed class HediffGiver_CommunicateDisease
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public double TryDropGerms() => new Random().NextDouble();

        [MethodImpl(MethodImplOptions.NoInlining)]
        public double TryInfectPawn() => new Random().NextDouble();
    }
}

namespace Skynet
{
    internal sealed class SkynetCorpseComp : ThingComp
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public Map? CompTick() => Find.CurrentMap;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public Map? CreateAgent(object? corpse, Map map, object? hediffs) => Find.CurrentMap;
    }
}
