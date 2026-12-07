using Multiplayer.Client;
using NUnit.Framework;

namespace Tests;

public class HskScenarioIsolationTests
{
    [Test]
    public void RestoresOnlyTheCurrentScenarioInReverseRegistrationOrder()
    {
        var restored = new List<string>();
        var actions = new List<(Func<bool> Pending, Action Restore)>
        {
            (() => true, () => restored.Add("other scenario")),
            (() => !restored.Contains("pawn"), () => restored.Add("pawn")),
            (() => !restored.Contains("job"), () => restored.Add("job")),
        };

        Assert.That(HskScenarioIsolation.Restore(actions, 1), Is.Empty);
        Assert.That(restored, Is.EqualTo(new[] { "job", "pawn" }));
    }

    [Test]
    public void AThrowingRestoreDoesNotPreventOtherOwnedStateFromBeingCleaned()
    {
        bool otherPending = true;
        var actions = new List<(Func<bool> Pending, Action Restore)>
        {
            (() => otherPending, () => otherPending = false),
            (() => true, () => throw new InvalidOperationException()),
        };

        var errors = HskScenarioIsolation.Restore(actions, 0);

        Assert.That(otherPending, Is.False);
        Assert.That(errors, Is.EqualTo(new[] { "restore[1]:InvalidOperationException", "restore[1]:still-pending" }));
    }

    [Test]
    public void SessionIsolationKeepsSessionsOpenedBeforeTheScenario()
    {
        var before = new HashSet<int> { 20, 40 };
        Assert.That(HskScenarioIsolation.AddedSince(new[] { 20, 41, 42 }, before), Is.EqualTo(new[] { 41, 42 }));
    }
}
