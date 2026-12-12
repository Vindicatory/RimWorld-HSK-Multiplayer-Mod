using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using Verse;

namespace Multiplayer.Tests
{
    public class HskTurretCommandSyncTests
    {
        [SetUp]
        public void Reset() => Client.Sync.methodBaseToInternalId.Clear();

        [Test]
        public void RegistersTheCombatExtendedOverrideAndBothTurretControls()
        {
            HskTurretCommandSync.Register();

            var registered = Client.Sync.methodBaseToInternalId.Keys;
            Assert.That(registered.All(method => method.DeclaringType == typeof(CombatExtended.Building_TurretGunCE)));
            Assert.That(registered.Select(method => method.Name),
                Is.EquivalentTo(new[] { "OrderAttack", "SyncedResetForcedTarget", "ToggleHoldFire" }));
            Assert.That(registered.Single(method => method.Name == "OrderAttack").GetParameters().Single().ParameterType,
                Is.EqualTo(typeof(LocalTargetInfo)));
        }

        [Test]
        public void ResolvesTheRegisteredAttackOrderOnDerivedCeTurret()
        {
            HskTurretCommandSync.Register();

            var attack = HskTurretCommandSync.ResolveControl(typeof(CombatExtended.Building_CIWS_CE), "OrderAttack",
                new[] { typeof(LocalTargetInfo) });

            Assert.That(attack.DeclaringType, Is.EqualTo(typeof(CombatExtended.Building_TurretGunCE)));
            Assert.That(Client.Sync.methodBaseToInternalId.ContainsKey(attack), Is.True);
        }

        [Test]
        public void ResolvesTheRegisteredPrivateHoldFireControlOnDerivedCeTurret()
        {
            HskTurretCommandSync.Register();

            var stopFire = HskTurretCommandSync.ResolveControl(typeof(CombatExtended.Building_CIWS_CE), "ToggleHoldFire", Type.EmptyTypes);

            Assert.That(stopFire.DeclaringType, Is.EqualTo(typeof(CombatExtended.Building_TurretGunCE)));
            Assert.That(Client.Sync.methodBaseToInternalId.ContainsKey(stopFire), Is.True);
        }

        [Test]
        public void KeepsTheExistingRegistrationIfAnotherCompatibilityModAlreadySyncedTheOrder()
        {
            var order = AccessTools.DeclaredMethod(typeof(CombatExtended.Building_TurretGunCE), "OrderAttack");
            Client.Sync.methodBaseToInternalId.Add(order, 23);

            Assert.DoesNotThrow(() => HskTurretCommandSync.Register());
            Assert.DoesNotThrow(() => HskTurretCommandSync.Register());

            Assert.That(Client.Sync.methodBaseToInternalId[order], Is.EqualTo(23));
            Assert.That(Client.Sync.methodBaseToInternalId.Count, Is.EqualTo(3));
        }
    }

    public class HskCorrectIngredientsTests
    {
        private readonly Harmony harmony = new("hsk-lab.tests.correct-ingredients");

        [OneTimeSetUp]
        public void InstallPatch() => harmony.CreateClassProcessor(typeof(HskCorrectIngredientsPatch)).Patch();

        [OneTimeTearDown]
        public void RemovePatch() => harmony.UnpatchAll(harmony.Id);

        [TearDown]
        public void ResetMultiplayer()
        {
            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = false;
        }

        [TestCase(true, false, false)]
        [TestCase(false, true, false)]
        [TestCase(false, false, true)]
        public void KeepsTheSpawnedLootAndOnlySkipsTheIngredientRewriteInMultiplayer(bool connected, bool reloading, bool rewrites)
        {
            Client.Multiplayer.Client = connected ? new object() : null;
            Client.Multiplayer.reloading = reloading;
            Rand.State = 100;
            var loot = new AssortedTweaks.SpawnedLoot();

            AssortedTweaks.CorrectIngredients.Postfix(loot);

            Assert.That(loot.IngredientsChanged, Is.EqualTo(rewrites));
            Assert.That(Rand.Next(), Is.EqualTo(rewrites ? 102 : 101));
        }
    }
}

namespace Multiplayer.Client
{
    internal static class Sync
    {
        public static readonly Dictionary<MethodBase, int> methodBaseToInternalId = new();

        public static TestFuelHandler RegisterSyncMethod(MethodInfo method)
        {
            methodBaseToInternalId.Add(method, methodBaseToInternalId.Count);
            return new TestFuelHandler(method.Name);
        }

        public static TestFuelHandler Field(Type type, string name) => new(name);
    }
}

namespace CombatExtended
{
    internal class VanillaTurret
    {
        public virtual void OrderAttack(LocalTargetInfo target) { }
    }

    internal class Building_TurretGunCE : VanillaTurret
    {
        public override void OrderAttack(LocalTargetInfo target) { }
        private void SyncedResetForcedTarget() { }
        private void ToggleHoldFire() { }
    }

    internal sealed class Building_CIWS_CE : Building_TurretGunCE { }
}

namespace Verse
{
    internal readonly struct LocalTargetInfo
    {
        public Pawn? Pawn => Thing as Pawn;
        public Thing? Thing { get; }

        public LocalTargetInfo(Thing thing) => Thing = thing;

        public static implicit operator LocalTargetInfo(Pawn pawn) => new(pawn);
    }
}

namespace AssortedTweaks
{
    internal sealed class SpawnedLoot
    {
        public bool IngredientsChanged;
    }

    internal static class CorrectIngredients
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Postfix(SpawnedLoot loot)
        {
            Rand.Next();
            loot.IngredientsChanged = true;
        }
    }
}
