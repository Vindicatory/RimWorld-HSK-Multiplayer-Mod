using System.Reflection;
using Multiplayer.Client.Patches;

namespace Multiplayer.Tests
{
    public class HskCeCommandRegistrationTests
    {
        [Test]
        public void RegistersCeCommandsWithTheirContextAndExposedParameters()
        {
            var registrations = new List<(string Name, int Context, int[] Exposed)>();
            HskCeCommandRegistration.Register(typeof(CombatExtended.TestAmmoCommands),
                method => method.Name == "PreviouslyRegistered",
                (method, context, exposed) => registrations.Add((method.Name, context, exposed)));

            Assert.That(registrations.Select(entry => entry.Name), Is.EquivalentTo(new[] { "SelectAmmo", "Reload" }));
            Assert.That(registrations.Single(entry => entry.Name == "SelectAmmo").Context, Is.EqualTo(2));
            Assert.That(registrations.Single(entry => entry.Name == "SelectAmmo").Exposed, Is.EqualTo(new[] { 0 }));
            Assert.That(registrations.Single(entry => entry.Name == "Reload").Context, Is.EqualTo(-1));
        }

        [Test]
        public void KeepsTheTwoLoadoutCommandsThatReturnTheCreatedLoadout()
        {
            var registered = new List<MethodInfo>();
            HskCeCommandRegistration.Register(typeof(CombatExtended.Dialog_ManageLoadouts),
                _ => false, (method, _, _) => registered.Add(method));

            Assert.That(registered.Select(method => method.Name), Is.EquivalentTo(new[] { "NewLoadout", "CopyLoadout" }));
        }

        [TestCase(false, true, true, false, 0)]
        [TestCase(true, false, false, false, 0)]
        [TestCase(true, true, false, true, 1)]
        public void OnlyTheUiEnqueuesAValidArtilleryOrder(bool ui, bool targetValid, bool original, bool accepted, int sends)
        {
            bool result = false;
            int sent = 0;
            bool runOriginal = HskCeUiCommit.SendAttack(ui, targetValid, () => sent++, ref result);

            Assert.That(runOriginal, Is.EqualTo(original));
            Assert.That(result, Is.EqualTo(accepted));
            Assert.That(sent, Is.EqualTo(sends));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RestoresTheLocalFireArcBeforeSendingItsNewValues(bool changed)
        {
            var before = (Angle: 0f, Span: 90f, Enabled: true);
            var after = changed ? (Angle: 15f, Span: 60f, Enabled: false) : before;
            var shared = after;
            var sent = new List<(float, float, bool)>();

            HskCeUiCommit.Commit(before, after, (left, right) => left == right, value => shared = value, value =>
            {
                Assert.That(shared, Is.EqualTo(before));
                sent.Add(value);
            });

            Assert.That(shared, Is.EqualTo(before));
            Assert.That(sent, Is.EqualTo(changed ? new[] { after } : Array.Empty<(float, float, bool)>()));
        }

        [Test]
        public void SendsTheCiwsSelectionWithoutLeavingTheLocalIgnoredListEdited()
        {
            var live = new List<int> { 3 };
            var before = live.ToList();
            live.Add(7);
            List<int>? sent = null;
            HskCeUiCommit.Commit(before, live.ToList(), (left, right) => left.SequenceEqual(right), previous =>
            {
                live.Clear();
                live.AddRange(previous);
            }, selected => sent = selected);

            Assert.That(live, Is.EqualTo(new[] { 3 }));
            Assert.That(sent, Is.EqualTo(new[] { 3, 7 }));
        }

        [Test]
        public void MultiplayerReadsTheActualEquipmentRatherThanAStatCachedFromAnotherItem()
        {
            float peerA = 5f;
            float peerB = 6f;

            Assert.That(HskCeUiCommit.ReadEquipmentStat(true, () => 17f, ref peerA), Is.False);
            Assert.That(HskCeUiCommit.ReadEquipmentStat(true, () => 17f, ref peerB), Is.False);
            Assert.That(peerA, Is.EqualTo(17f));
            Assert.That(peerB, Is.EqualTo(17f));
            Assert.That(HskCeUiCommit.ReadEquipmentStat(false, () => throw new InvalidOperationException(), ref peerA), Is.True);
        }

        [Test]
        public void RegistersTheAutoloaderActionOnceAsAnInstanceCommand()
        {
            var method = HskCeCommandRegistration.FindControl(typeof(CombatExtended.TestAmmoCommands), "DropAmmo", _ => false);
            Assert.That(method?.IsStatic, Is.False);
            Assert.That(HskCeCommandRegistration.FindControl(typeof(CombatExtended.TestAmmoCommands), "DropAmmo", _ => true), Is.Null);
            Assert.That(HskCeCommandRegistration.FindControl(typeof(CombatExtended.TestAmmoCommands), "CanReload", _ => false), Is.Null);
        }

        [Test]
        public void AmmoUsesItsTurretWhenAvailableAndFallsBackForAnAutoloaderWithoutAWeapon()
        {
            var turret = new object();
            var autoloader = new object();
            bool IsTurret(object? value) => ReferenceEquals(value, turret);

            Assert.That(HskCeUiCommit.TurretOwner(autoloader, null, IsTurret), Is.Null);
            Assert.That(HskCeUiCommit.TurretOwner(autoloader, turret, IsTurret), Is.SameAs(turret));
            Assert.That(HskCeUiCommit.TurretOwner(turret, null, IsTurret), Is.SameAs(turret));
        }

        [Test]
        public void LoadoutAttachmentsOnlyApplyToTheExpectedSlot()
        {
            var platform = new object();

            Assert.That(HskCeUiCommit.MatchesSlot(0, 1, platform, platform), Is.True);
            Assert.That(HskCeUiCommit.MatchesSlot(0, 1, new object(), platform), Is.False);
            Assert.That(HskCeUiCommit.MatchesSlot(1, 1, platform, platform), Is.False);
        }
    }
}

namespace CombatExtended.Compatibility
{
    internal static class Multiplayer
    {
        [AttributeUsage(AttributeTargets.Method)]
        public sealed class SyncMethodAttribute : Attribute
        {
            public int syncContext = -1;
            public int[]? exposeParameters;
        }
    }
}

namespace CombatExtended
{
    internal sealed class TestAmmoCommands
    {
        [Compatibility.Multiplayer.SyncMethod(syncContext = 2, exposeParameters = new[] { 0 })]
        public static void SelectAmmo(int ammo) { }

        [Compatibility.Multiplayer.SyncMethod]
        public void Reload() { }

        [Compatibility.Multiplayer.SyncMethod]
        public void PreviouslyRegistered() { }

        [Compatibility.Multiplayer.SyncMethod]
        public static void OutParameter(out int value) => value = 0;

        [Compatibility.Multiplayer.SyncMethod]
        public static bool CanReload() => true;

        public void DropAmmo() { }
    }

    internal sealed class Loadout { }

    internal sealed class Dialog_ManageLoadouts
    {
        [Compatibility.Multiplayer.SyncMethod]
        private static Loadout NewLoadout() => new();

        [Compatibility.Multiplayer.SyncMethod]
        private static Loadout CopyLoadout(Loadout previous) => previous;

        [Compatibility.Multiplayer.SyncMethod]
        private static bool FindLoadout() => false;
    }
}
