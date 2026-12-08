using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Desyncs;
using Multiplayer.Client.Patches;
using RimWorld;
using Verse;

namespace Verse
{
    internal sealed class Mote(Thing? target) : Thing
    {
        public readonly MoteLink link1 = new(new MoteTarget(target));
    }

    internal sealed record MoteLink(MoteTarget Target);
    internal sealed record MoteTarget(Thing? Thing);
    internal sealed class Corpse(Pawn inner) : Thing { public Pawn InnerPawn => inner; }
    internal sealed class Pawn_DrawTracker { public readonly PawnRenderer renderer = new(); }
    internal sealed class PawnRenderer
    {
        public readonly PawnRenderTree renderTree = new();
        public object? BodyGraphic { get; set; }
    }

    internal sealed class PawnRenderTree { public bool Resolved => true; }

    internal sealed class Graphic_PawnBodySilhouette(Pawn pawn)
    {
        private readonly Pawn lastPawn = pawn;
        public int Draws { get; private set; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void DrawWorker(Thing thing)
        {
            var target = ((Mote)thing).link1.Target.Thing;
            var body = (target as Corpse)?.InnerPawn ?? (target as Pawn) ?? lastPawn;
            if (body.Drawer.renderer.BodyGraphic == null)
                throw new NullReferenceException();
            Draws++;
        }
    }
}

namespace RimWorld
{
    internal sealed class GeneSet(params ushort[] ids)
    {
        public sealed record Gene(ushort shortHash);
        public List<Gene> GenesListForReading { get; } = ids.Select(id => new Gene(id)).ToList();
        private string? name;
        public string Label
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            get { if (string.IsNullOrEmpty(name)) GenerateName(); return name!; }
        }
        public bool ThrowOnGenerate;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void GenerateName()
        {
            name = Rand.Next().ToString();
            if (ThrowOnGenerate) throw new InvalidOperationException();
        }
    }
}

namespace Multiplayer.Tests
{
    public class HskPresentationRandomTests
    {
        private readonly Harmony harmony = new("hsk-lab.tests.presentation-random");

        [OneTimeSetUp]
        public void InstallPatch()
        {
            harmony.CreateClassProcessor(typeof(HskPresentationRandomPatch)).Patch();
            harmony.CreateClassProcessor(typeof(HskPresentationRandomPatch.SnowMeshRefresh)).Patch();
            harmony.CreateClassProcessor(typeof(HskPresentationRandomPatch.PawnSilhouette)).Patch();
            harmony.CreateClassProcessor(typeof(HskPresentationRandomPatch.GeneSetName)).Patch();
        }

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
        public void ResetClient()
        {
            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = false;
        }

        [Test]
        public void PawnSilhouetteWaitsForTheLinkedBodyGraphicAndAllowsCachedPawns()
        {
            var pawn = new Pawn();
            var mote = new Mote(new Corpse(pawn));
            var graphic = new Graphic_PawnBodySilhouette(pawn);

            graphic.DrawWorker(mote);
            Assert.That(graphic.Draws, Is.Zero);

            pawn.Drawer.renderer.BodyGraphic = new object();
            graphic.DrawWorker(mote);
            graphic.DrawWorker(new Mote(null));
            Assert.That(graphic.Draws, Is.EqualTo(2));
            Assert.That(mote.link1.Target.Thing, Is.TypeOf<Corpse>());
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SnowMeshRefreshKeepsPathCostsAndDoesNotSpendInspirationRandomness(bool playing)
        {
            Client.Multiplayer.Client = playing ? new object() : null;
            Client.Multiplayer.reloading = !playing;
            var grid = new SnowGrid();
            grid.SetDepth(0.5f, 0.51f);
            grid.SetDepth(0.48f, 0.52f);
            grid.SetDepth(0.2f, 0.8f);
            Assert.That(grid.MeshUpdates, Is.GreaterThanOrEqualTo(1));
            Assert.That(grid.PathUpdates, Is.EqualTo(2));
            Assert.That(Rand.Next(), Is.EqualTo(101));

            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = false;
            grid.SetDepth(0.5f, 0.51f);
            Assert.That(Rand.Next(), Is.EqualTo(103));
        }

        [Test]
        public void CachedAndUncachedGeneLabelsAgreeWithoutSpendingCommandRandomness()
        {
            var warm = new GeneSet(2, 7);
            var cold = new GeneSet(2, 7);
            _ = warm.Label;
            Rand.State = 782;
            Assert.That(cold.Label, Is.EqualTo(warm.Label));
            Assert.That(new GeneSet(2, 8).Label, Is.Not.EqualTo(warm.Label));
            Assert.That(Rand.State, Is.EqualTo(782));
            Assert.Throws<InvalidOperationException>(() => { _ = new GeneSet(2) { ThrowOnGenerate = true }.Label; });
            Assert.That(Rand.State, Is.EqualTo(782));
            Assert.That(DeferredStackTracing.ignoreTraces, Is.Zero);
            var explicitlyNamed = new GeneSet(2);
            explicitlyNamed.GenerateName();
            Assert.That(explicitlyNamed.Label, Is.EqualTo("783"));
            Assert.That(Rand.State, Is.EqualTo(783));
            Client.Multiplayer.Client = null;
            _ = new GeneSet(2).Label;
            Assert.That(Rand.State, Is.EqualTo(784));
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
        public void ShieldFeedbackPreservesGameplayRandomnessAndStillBreaksTheShield()
        {
            var shield = new CompShield();
            shield.AbsorbedDamage();
            shield.Break();

            Assert.That(shield.Energy, Is.Zero);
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

namespace Verse
{
    internal sealed class SnowGrid
    {
        public int MeshUpdates { get; private set; }
        public int PathUpdates { get; private set; }

        public void SetDepth(float oldDepth, float newDepth) => CheckVisualOrPathCostChange(oldDepth, newDepth);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void CheckVisualOrPathCostChange(float oldDepth, float newDepth)
        {
            if (Math.Abs(newDepth - oldDepth) > 0.15f || Rand.Value < 0.0125f)
                MeshUpdates++;
            if ((oldDepth < 0.5f) != (newDepth < 0.5f))
                PathUpdates++;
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
