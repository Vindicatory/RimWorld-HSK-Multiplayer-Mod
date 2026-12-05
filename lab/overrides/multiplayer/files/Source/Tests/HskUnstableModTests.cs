using Multiplayer.Client.Patches;

namespace Multiplayer.Tests
{
    public class HskUnstableModTests
    {
        [Test]
        public void CheckpointOnlyRequiresCargoAfterAnObservedDispatch()
        {
            Assert.That(HskStargateTransfer.VerifyCheckpoint(false, "in-transit", () => throw new InvalidOperationException()), Is.False);
            Assert.That(HskStargateTransfer.VerifyCheckpoint(true, "in-transit", () => "in-transit"), Is.True);
            Assert.Throws<InvalidOperationException>(() => HskStargateTransfer.VerifyCheckpoint(true, "in-transit", () => "empty"));
        }
        [Test]
        public void ResolvesTheActualInstanceControlsInsteadOfUsingTheLegacyApiVersionGate()
        {
            var assembly = typeof(DefensivePositions.TestManager).Assembly;
            var commands = HskModCommandResolver.FindInstanceCommands(assembly, "DefensivePositions.",
                new[] { ("TestManager", "Toggle"), ("TestManager", "set_LastUsed") });
            Assert.That(commands.Select(command => command.Name), Is.EqualTo(new[] { "Toggle", "set_LastUsed" }));
            Assert.That(HskModCommandResolver.FindInstanceCommands(assembly, "DefensivePositions.",
                new[] { ("TestManager", "WrongControl") }), Is.Null);
        }

        [Test]
        public void DispatchMovesTheExistingCargoOnlyOnceAndRejectsAnotherSendWhileInTransit()
        {
            var pawn = new object();
            var staged = new List<object> { pawn };
            var transit = new List<object>();
            int owner = -1;
            Assert.That(HskStargateTransfer.TrySend(staged, transit, 36, ref owner), Is.True);
            Assert.That(staged, Is.Empty);
            Assert.That(transit.Single(), Is.SameAs(pawn));
            Assert.That(owner, Is.EqualTo(36));
            staged.Add(new object());
            Assert.That(HskStargateTransfer.TrySend(staged, transit, 36, ref owner), Is.False);
            Assert.That(staged, Has.Count.EqualTo(1));
        }

        [Test]
        public void RecallRetainsUnplacedOccupantsAndOnlyLetsTheOwningFactionRetry()
        {
            var waiting = new object();
            var placed = new object();
            var transit = new List<object> { waiting, placed };
            int owner = 36;
            Assert.That(HskStargateTransfer.Recall(transit, 37, ref owner, _ => throw new InvalidOperationException()), Is.Zero);
            Assert.That(HskStargateTransfer.Recall(transit, 36, ref owner, pawn => ReferenceEquals(pawn, placed)), Is.EqualTo(1));
            Assert.That(transit.Single(), Is.SameAs(waiting));
            Assert.That(owner, Is.EqualTo(36));
            Assert.That(HskStargateTransfer.Recall(transit, 36, ref owner, _ => true), Is.EqualTo(1));
            Assert.That(owner, Is.EqualTo(-1));
        }
    }
}

namespace DefensivePositions
{
    internal sealed class TestManager
    {
        internal int LastUsed { get; set; }
        internal void Toggle(bool enabled) { }
        internal bool WrongControl() => false;
    }
}
