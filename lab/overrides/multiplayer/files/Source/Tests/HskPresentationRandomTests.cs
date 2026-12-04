using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Desyncs;
using Multiplayer.Client.Patches;
using RimWorld;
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
            AIRobot.MoteThrowHelper.Motes = 0;
            SK.Util.Trails = 0;
            Flecker.CompFlecker.Particles = 0;
            FleckMaker.Particles = 0;
        }

        [TearDown]
        public void ResetClient() => Client.Multiplayer.Client = null;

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

        [TestCase(false)]
        [TestCase(true)]
        public void RobotBatteryAndMissingRobotMotesPreserveTheNextGameplayDraw(bool visible)
        {
            AIRobot.MoteThrowHelper.ThrowBatteryXYZ(visible);
            AIRobot.MoteThrowHelper.ThrowNoRobotSign(visible);

            Assert.That(AIRobot.MoteThrowHelper.Motes, Is.EqualTo(visible ? 2 : 0));
            Assert.That(Rand.Next(), Is.EqualTo(101));
            Assert.That(DeferredStackTracing.ignoreTraces, Is.Zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CombatExtendedSmokeKeepsTheProjectileRollInTheGameStream(bool drawTrail)
        {
            SK.Util.ThrowSmokeForRocketsandMortars(drawTrail);

            Assert.That(SK.Util.Trails, Is.EqualTo(drawTrail ? 1 : 0));
            Assert.That(Rand.Next(), Is.EqualTo(101));
            Assert.That(DeferredStackTracing.ignoreTraces, Is.Zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ViewportLocalFlecksDoNotSpendGameplayRandomness(bool visible)
        {
            if (visible)
                Flecker.CompFlecker.ThrowFleck();

            Assert.That(Flecker.CompFlecker.Particles, Is.EqualTo(visible ? 1 : 0));
            Assert.That(Rand.Next(), Is.EqualTo(101));
        }

        [TestCase(false, 0)]
        [TestCase(true, 5)]
        public void PortalRaidKeepsTheDrawsForItsPawnsAndPortalOnTheSharedStream(bool visible, int particles)
        {
            int portalRoll = SK.Events.IncidentWorker_PortalRaid.Spawn(visible);

            Assert.That(FleckMaker.Particles, Is.EqualTo(particles));
            Assert.That(portalRoll, Is.EqualTo(102));
            Assert.That(Rand.State, Is.EqualTo(102));
            Assert.That(DeferredStackTracing.ignoreTraces, Is.Zero);
        }
    }
}

namespace SK.Events
{
    internal static class IncidentWorker_PortalRaid
    {
        public static int Spawn(bool visible)
        {
            Rand.Next();
            FleckMaker.ThrowHeatGlow(visible);
            FleckMaker.ThrowHeatGlow(visible);
            FleckMaker.ThrowFireGlow(visible);
            FleckMaker.ThrowFireGlow(visible);
            FleckMaker.ThrowMetaPuffs(visible);
            return Rand.Next();
        }
    }
}

namespace RimWorld
{
    internal static class FleckMaker
    {
        public static int Particles;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void ThrowHeatGlow(bool visible) => Spawn(visible);

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void ThrowFireGlow(bool visible) => Spawn(visible);

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void ThrowMetaPuffs(bool visible)
        {
            Rand.Next();
            Spawn(visible);
        }

        private static void Spawn(bool visible)
        {
            if (!visible)
                return;
            Rand.Next();
            Particles++;
        }
    }
}

namespace Flecker
{
    internal static class CompFlecker
    {
        public static int Particles;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void ThrowFleck()
        {
            Rand.Next();
            Particles++;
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

    internal sealed class ProjectileCE_Bullet_RL { }

    internal static class Util
    {
        public static int Trails;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void ThrowSmokeForRocketsandMortars(bool drawTrail)
        {
            if (!drawTrail)
                return;
            Rand.Next();
            Rand.Next();
            Rand.Next();
            Trails++;
        }
    }
}

namespace AIRobot
{
    internal static class MoteThrowHelper
    {
        public static int Motes;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void ThrowBatteryXYZ(bool visible) => SpawnMote(visible);

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void ThrowNoRobotSign(bool visible) => SpawnMote(visible);

        private static void SpawnMote(bool visible)
        {
            if (!visible)
                return;
            Rand.Next();
            Rand.Next();
            Motes++;
        }
    }
}
