using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using UnityEngine;
using Verse;
using UnityRandom = UnityEngine.Random;

namespace Multiplayer.Tests
{
    public class HskCombatAndWanderRandomTests
    {
        private readonly Harmony harmony = new("hsk-lab.tests.combat-and-wander-random");

        [OneTimeSetUp]
        public void InstallPatch()
        {
            harmony.CreateClassProcessor(typeof(HskCombatAndWanderRandom)).Patch();
            harmony.CreateClassProcessor(typeof(HskSnapOutWanderCheckpoint)).Patch();
        }

        [OneTimeTearDown]
        public void UninstallPatch() => harmony.UnpatchAll(harmony.Id);

        [TearDown]
        public void Reset()
        {
            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = false;
            Scribe.mode = LoadSaveMode.Inactive;
        }

        [Test]
        public void MortarSpreadAndShellingRollsMatchWithDifferentUnityRandomStates()
        {
            Client.Multiplayer.Client = new object();
            UnityRandom.Result = 8;
            Rand.State = 34;
            var host = new CombatExtended.Verb_ShootMortarCE().GetImpactOffset();
            float hostShelling = CombatExtended.CE_Utility.RandomGaussian();

            UnityRandom.Result = 92;
            Rand.State = 34;
            var client = new CombatExtended.Verb_ShootMortarCE().GetImpactOffset();
            float clientShelling = CombatExtended.CE_Utility.RandomGaussian();

            Assert.That(host, Is.EqualTo(client));
            Assert.That(client.x * client.x + client.y * client.y, Is.EqualTo(0.35f).Within(0.000001f));
            Assert.That(hostShelling, Is.EqualTo(clientShelling));
            Assert.That(Rand.State, Is.EqualTo(38));

            Client.Multiplayer.Client = null;
            Assert.That(new CombatExtended.Verb_ShootMortarCE().GetImpactOffset(), Is.EqualTo(UnityRandom.insideUnitCircle));
            Assert.That(CombatExtended.CE_Utility.RandomGaussian(), Is.EqualTo(UnityRandom.value * 2));
            Assert.That(Rand.State, Is.EqualTo(38));
        }

        [Test]
        public void CommonSenseWanderJobDelayUsesTheMapStreamDuringPlayAndReplay()
        {
            Client.Multiplayer.Client = new object();
            Rand.State = 63;
            UnityRandom.Result = 1;
            Assert.That(CommonSense.JobGiver_Wander_TryGiveJob_CommonSensePatch.Postfix(), Is.EqualTo(464));

            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = true;
            Rand.State = 63;
            UnityRandom.Result = 3;
            Assert.That(CommonSense.JobGiver_Wander_TryGiveJob_CommonSensePatch.Postfix(), Is.EqualTo(464));
            Assert.That(Rand.State, Is.EqualTo(64));

            Client.Multiplayer.reloading = false;
            Assert.That(CommonSense.JobGiver_Wander_TryGiveJob_CommonSensePatch.Postfix(), Is.EqualTo(403));
            Assert.That(Rand.State, Is.EqualTo(64));
        }

        [Test]
        public void SnapOutRebuildsBothWanderToilsWithoutMapRegionsOrRandomDraws()
        {
            Client.Multiplayer.reloading = true;
            Scribe.mode = LoadSaveMode.PostLoadInit;
            var pawn = new Pawn();
            var driver = new SnapOut.JobDriver_SnappingOut();
            Rand.State = 120;

            Assert.That(driver.MakeNewToils(pawn).Select(cell => cell.X), Is.EqualTo(new[] { 10, 20 }));
            Assert.That(Rand.State, Is.EqualTo(120));

            Client.Multiplayer.reloading = false;
            Client.Multiplayer.Client = new object();
            Scribe.mode = LoadSaveMode.Inactive;
            pawn.Map = new Map();
            Assert.That(driver.MakeNewToils(pawn).Select(cell => cell.X), Is.EqualTo(new[] { 11, 21 }));
            Assert.That(Rand.State, Is.EqualTo(122));
        }
    }
}

namespace SnapOut
{
    internal sealed class JobDriver_SnappingOut
    {
        public IEnumerable<IntVec3> MakeNewToils(Pawn pawn)
        {
            yield return RimWorld.RCellFinder.RandomWanderDestFor(pawn, new IntVec3(10), 0.3f, null, Danger.Some, false);
            yield return RimWorld.RCellFinder.RandomWanderDestFor(pawn, new IntVec3(20), 2f, null, Danger.Some, false);
        }
    }
}

namespace RimWorld
{
    internal static class RCellFinder
    {
        public static IntVec3 RandomWanderDestFor(Pawn pawn, IntVec3 root, float radius,
            Func<Pawn, IntVec3, IntVec3, bool>? validator, Danger danger, bool canBashDoors)
        {
            if (pawn.Map == null) throw new InvalidOperationException("Map regions are unavailable.");
            Rand.Next();
            return new IntVec3(root.X + 1);
        }
    }
}

namespace Verse
{
    internal enum Danger { Some }
}

namespace CombatExtended
{
    internal sealed class Verb_ShootMortarCE
    {
        public Vector2 GetImpactOffset() => ShiftGlobalTarget();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private Vector2 ShiftGlobalTarget() => UnityRandom.insideUnitCircle;
    }

    internal static class CE_Utility
    {
        public static int CasingCell;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool MakeCasingFilth(IntVec3 cell, Map map)
        {
            CasingCell = cell.X;
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static float RandomGaussian() => UnityRandom.value + UnityRandom.value;
    }
}

namespace CommonSense
{
    internal static class JobGiver_Wander_TryGiveJob_CommonSensePatch
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int Postfix() => UnityRandom.Range(400, 800);
    }
}
