using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Desyncs;
using Multiplayer.Client.Patches;
using Verse;

namespace Multiplayer.Tests
{
    public class HskPresentationRandomTests
    {
        private readonly Harmony harmony = new("hsk-lab.tests.presentation-random");

        [OneTimeSetUp]
        public void InstallPatch() => harmony.CreateClassProcessor(typeof(HskPresentationRandomPatch)).Patch();

        [OneTimeTearDown]
        public void RemovePatch() => harmony.UnpatchAll(harmony.Id);

        [SetUp]
        public void Reset()
        {
            Client.Multiplayer.Client = new object();
            Rand.State = 100;
            DeferredStackTracing.ignoreTraces = 0;
            SK.SK_Motes.Particles = 0;
        }

        [Test]
        public void DrawingSmokeAndSkippingSmokeLeaveTheSameNextGameplayDraw()
        {
            SK.SK_Motes.ThrowSmoke(false);
            int skipped = Rand.Next();
            Rand.State = 100;

            SK.SK_Motes.ThrowSmoke(true);

            Assert.That(SK.SK_Motes.Particles, Is.EqualTo(1));
            Assert.That(Rand.Next(), Is.EqualTo(skipped));
            Assert.That(DeferredStackTracing.ignoreTraces, Is.Zero);
        }

        [Test]
        public void LocalShieldFeedbackStillPlaysAndAnExceptionRestoresState()
        {
            var shield = new SK.Apparel_PersonalNanoShield();

            Assert.Throws<InvalidOperationException>(() => shield.AbsorbedDamage());

            Assert.That(shield.PlayedSound, Is.True);
            Assert.That(Rand.State, Is.EqualTo(100));
            Assert.That(DeferredStackTracing.ignoreTraces, Is.Zero);
        }

        [Test]
        public void VanillaGameplayDrawAfterPoisonSmokeRemainsInTheMapStream()
        {
            var plant = new SK.ClusterPlant_BlackLotus();
            plant.TickRare();

            Assert.That(plant.DecayRoll, Is.EqualTo(101));
            Assert.That(Rand.State, Is.EqualTo(101));
        }

        [Test]
        public void SmokeUsesTheOriginalRandomStreamOutsideMultiplayer()
        {
            Client.Multiplayer.Client = null;

            SK.SK_Motes.ThrowSmoke(true);

            Assert.That(Rand.State, Is.EqualTo(104));
        }
    }
}

// These stand-ins expose the same patch targets without loading HSK or starting Unity.
namespace SK
{
    internal static class SK_Motes
    {
        public static int Particles;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void ThrowSmoke(bool visible)
        {
            if (!visible)
                return;
            for (int i = 0; i < 4; i++)
                Rand.Next();
            Particles++;
        }
    }

    internal sealed class Apparel_PersonalNanoShield
    {
        public bool PlayedSound { get; private set; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void AbsorbedDamage()
        {
            PlayedSound = true;
            Rand.Next();
            throw new InvalidOperationException();
        }
    }

    internal sealed class ClusterPlant_BlackLotus
    {
        public int DecayRoll { get; private set; }

        public void TickRare()
        {
            ThrowPoisonSmoke();
            DecayRoll = Rand.Next();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ThrowPoisonSmoke() => Rand.Next();
    }
}
