using Multiplayer.Client;

namespace Multiplayer.Tests;

public class HskScenarioReplayTests
{
    [Test]
    public void ReportsMissingCommandAtTheDeadline()
    {
        var replay = new HskScenarioReplay(100, 2);
        Assert.That(replay.Result(279), Is.Null);
        Assert.That(replay.Result(280), Is.EqualTo("missing-command"));
    }

    [Test]
    public void ConfirmsExactlyOneReplayFromTheExpectedPlayer()
    {
        var replay = new HskScenarioReplay(100, 2);
        replay.Observe(2, 104);
        Assert.That(replay.Tick, Is.EqualTo(104));
        Assert.That(replay.Result(109), Is.Null);
        Assert.That(replay.Result(110), Is.EqualTo("replayed"));
    }

    [TestCase(2, true, "duplicate-command")]
    [TestCase(1, false, "wrong-player")]
    public void RejectsDuplicateOrWrongPlayer(int sender, bool twice, string expected)
    {
        var replay = new HskScenarioReplay(100, 2);
        replay.Observe(sender, 104);
        if (twice)
            replay.Observe(sender, 105);
        Assert.That(replay.Result(105), Is.EqualTo(expected));
    }

    [Test]
    public void RejectsAReplayOnTheWrongEntity()
    {
        var replay = new HskScenarioReplay(100, 2);
        replay.Observe(2, 104, matchesTarget: false);
        Assert.That(replay.Result(104), Is.EqualTo("wrong-target"));
    }
}
