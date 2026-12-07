using Multiplayer.Client;
using NUnit.Framework;

namespace Tests;

public class HskShipCountdownTests
{
    [Test]
    public void TestShipWaitsForCancellationWhileOrdinaryShipExpires()
    {
        float testTime = 0.125f;
        float ordinaryTime = testTime;

        for (int i = 0; i < 20; i++)
            Assert.That(HskShipCountdown.Advance(ref testTime, 0.125f, heldForQuicktest: true), Is.False);
        Assert.That(testTime, Is.EqualTo(0.125f));
        Assert.That(HskShipCountdown.Advance(ref ordinaryTime, 0.125f, heldForQuicktest: false), Is.True);
        Assert.That(HskShipCountdown.Advance(ref ordinaryTime, 0.125f, heldForQuicktest: false), Is.False);
    }

    [TestCase(109ul, false)]
    [TestCase(701ul, false)]
    [TestCase(983ul, true)]
    public void FinishUsesSharedRandomAndRestoresPeerState(ulong localState, bool throws)
    {
        ulong randomState = localState;
        ulong sharedState = 70;
        var states = new Stack<ulong>();
        void Run() => HskShipCountdown.Finish(ref sharedState, () => states.Push(randomState),
            () => randomState = states.Pop(), () => randomState, state => randomState = state, () =>
            {
                Assert.That(randomState, Is.EqualTo(70ul));
                randomState += 3;
                if (throws) throw new InvalidOperationException();
            });

        if (throws) Assert.Throws<InvalidOperationException>(Run);
        else Run();
        Assert.That(sharedState, Is.EqualTo(73ul));
        Assert.That(randomState, Is.EqualTo(localState));
        Assert.That(states, Is.Empty);
    }
}
