using System.Reflection;
using System.Collections;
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

        [Test]
        public void ResolvesALoadoutSlotByStableIdAfterLoadoutOrderChanges()
        {
            var selected = new object();
            var other = new TestLoadout(4, new[] { new object() });
            var owner = new TestLoadout(9, new[] { new object(), selected });
            var sender = new[] { other, owner };
            var receiver = new[] { owner, other };

            var key = HskCeCommandRegistration.FindSlot(sender, selected, item => ((TestLoadout)item).Id,
                item => ((TestLoadout)item).Slots);

            Assert.That(key, Is.EqualTo((9, 1)));
            var resolved = receiver.Single(item => item.Id == key.LoadoutId);
            Assert.That(HskCeCommandRegistration.ReadSlot<object>(resolved.Slots, key.Index), Is.SameAs(selected));
        }

        [TestCase(true, 1, true)]
        [TestCase(true, 0, false)]
        [TestCase(false, 1, false)]
        public void OnlyTheClearActionIsQueuedInMultiplayer(bool multiplayer, int option, bool expected)
        {
            Assert.That(HskCeUiCommit.ShouldSyncSlotClear(multiplayer, option), Is.EqualTo(expected));
        }

        [Test]
        public void ParentChangesAllowClearingAndRejectAConcurrentCycleOrMissingParent()
        {
            var parents = new Dictionary<int, int> { [5] = 0, [6] = 5, [7] = 0, [8] = 8 };
            int? ParentOf(int id) => parents.TryGetValue(id, out int parent) ? parent : null;

            Assert.That(HskCeCommandRegistration.CanSetLoadoutParent(5, 0, ParentOf), Is.True);
            Assert.That(HskCeCommandRegistration.CanSetLoadoutParent(5, 7, ParentOf), Is.True);
            Assert.That(HskCeCommandRegistration.CanSetLoadoutParent(5, 6, ParentOf), Is.False);
            Assert.That(HskCeCommandRegistration.CanSetLoadoutParent(5, 8, ParentOf), Is.False);
            Assert.That(HskCeCommandRegistration.CanSetLoadoutParent(5, 9, ParentOf), Is.False);
        }

        [Test]
        public void ReceivingLoadoutDeletionDoesNotRequireTheOtherPeerToHaveTheDialogOpen()
        {
            var dialog = new object();
            var updates = new List<object>();
            HskCeCommandRegistration.IfDialogOpen<object>(null!, updates.Add);
            HskCeCommandRegistration.IfDialogOpen(dialog, updates.Add);

            Assert.That(updates, Is.EqualTo(new[] { dialog }));
        }

        [Test]
        public void MissingLoadoutsAndSlotsDoNotResolveToAnotherSlot()
        {
            Assert.That(HskCeCommandRegistration.FindSlot(new[] { new TestLoadout(4, new[] { new object() }) },
                new object(), item => ((TestLoadout)item).Id, item => ((TestLoadout)item).Slots), Is.EqualTo((-1, -1)));
            Assert.That(HskCeCommandRegistration.ReadSlot<object>(null!, 0), Is.Null);
            Assert.That(HskCeCommandRegistration.ReadSlot<object>(new[] { new object() }, 1), Is.Null);
        }

        private sealed record TestLoadout(int Id, IList Slots);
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
