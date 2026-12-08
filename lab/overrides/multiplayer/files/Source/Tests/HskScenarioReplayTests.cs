using Multiplayer.Client;

namespace Multiplayer.Tests;

public class HskScenarioReplayTests
{
    [TestCase(true, false, true, false, false, true)]
    [TestCase(true, true, true, false, false, false)]
    [TestCase(true, false, false, false, false, false)]
    [TestCase(true, false, true, true, true, false)]
    [TestCase(false, false, true, false, false, false)]
    public void OnlyAnUnavailableAndUnissuedBurstIsSkipped(bool burst, bool reserved, bool searched,
        bool found, bool issued, bool skip) =>
        Assert.That(HskLiveCheckBudget.MissingFiringLane(burst, reserved, searched, found, issued), Is.EqualTo(skip));

    [TestCase(-1435, true, false)]
    [TestCase(-1435, false, true)]
    [TestCase(15, false, false)]
    public void ReloadTravelAndTimedWorkShareTheBoundedExtension(int ticksLeft, bool moving, bool expired)
    {
        bool active = HskLiveCheckBudget.ActiveReloadToil(ticksLeft, moving);
        Assert.That(HskLiveCheckBudget.Expired(1800, 5000, true, active), Is.EqualTo(expired));
        Assert.That(HskLiveCheckBudget.Expired(2400, 5000, true, active), Is.True);
    }

    [TestCase(true, true, true)]
    [TestCase(true, false, false)]
    [TestCase(false, false, true)]
    public void DeadlineCanObserveAnIssuedReloadWithoutStartingAnotherCommand(bool expired, bool awaiting, bool expected)
        => Assert.That(HskLiveCheckBudget.CanObserveTurret(expired, awaiting), Is.EqualTo(expected));

    [Test]
    public void MovingAmmoCanReachTheTurretPastTheBaseDeadlineButAStalledPathExpires()
    {
        var wait = new HskReloadWait();
        Assert.That(wait.ObserveTravel(1500, 19, false, 5), Is.EqualTo(1800));
        Assert.That(wait.ObserveTravel(1920, 19, true, 87), Is.EqualTo(2220));
        long deadline = wait.ObserveTravel(2399, 19, true, 44);
        Assert.That(HskLiveCheckBudget.Expired(2400, 5000, true, true, deadline), Is.False);
        Assert.That(wait.ObserveTravel(2500, 19, true, 50), Is.EqualTo(deadline));
        Assert.That(wait.ObserveTravel(2510, 19, false, 2), Is.EqualTo(deadline));
        Assert.That(wait.ObserveTravel(2520, 20, true, 1), Is.Zero);
        Assert.That(wait.ObserveTravel(2550, 19, true, 0), Is.EqualTo(deadline));
        Assert.That(HskLiveCheckBudget.Expired(2700, 5300, true, true, deadline), Is.True);
        Assert.That(HskLiveCheckBudget.Expired(2450, 7200, true, true, wait.ObserveTravel(2450, 19, true, 35)), Is.True);
    }

    [Test]
    public void SlowReloadGetsItsActualDurationOnceAndStillHasAHardStop()
    {
        var wait = new HskReloadWait();
        Assert.That(wait.Deadline(400, 19, -1), Is.Zero);
        long deadline = wait.Deadline(2000, 19, 737);
        Assert.That(HskLiveCheckBudget.Expired(2400, 5000, true, true, wait.Deadline(2400, 19, 337)), Is.False);
        Assert.That(wait.Deadline(2500, 19, 737), Is.EqualTo(deadline));
        Assert.That(wait.Deadline(2500, 20, 737), Is.Zero);
        Assert.That(HskLiveCheckBudget.Expired((int)deadline, 6000, true, true, deadline), Is.True);
        Assert.That(HskLiveCheckBudget.Expired(2400, 7200, true, true, deadline), Is.True);
    }

    [Test]
    public void GivesAnActiveReloadBoundedTimeToFinishItsCurrentToil()
    {
        Assert.That(HskLiveCheckBudget.Expired(1800, 5000, full: true, reloadInProgress: true), Is.False);
        Assert.That(HskLiveCheckBudget.Expired(1800, 5000, full: true), Is.True);
        Assert.That(HskLiveCheckBudget.Expired(2400, 5000, full: true, reloadInProgress: true), Is.True);
        Assert.That(HskLiveCheckBudget.Expired(1900, 7200, full: true, reloadInProgress: true), Is.True);
    }

    [TestCase(1594, 3000, true, false)]
    [TestCase(1800, 3001, true, true)]
    [TestCase(2, 7200, true, true)]
    [TestCase(2, 900, false, true)]
    public void FullLiveChecksAllowMapTimeWhileKeepingADeadline(int mapTicks, int sessionTicks, bool full, bool expired)
    {
        Assert.That(HskLiveCheckBudget.Expired(mapTicks, sessionTicks, full), Is.EqualTo(expired));
    }

    [TestCase(-1000, 66, true)]
    [TestCase(-1000, -1000, false)]
    [TestCase(61, 61, false)]
    [TestCase(-1000, 59, false)]
    public void ChecksTheChangedInteractionTimeAgainstTheMapClock(int previous, int observed, bool succeeds)
    {
        var probe = new HskMapEventProbe(60, previous);
        Assert.That(probe.Observed(observed), Is.EqualTo(succeeds));
    }

    [Test]
    public void ACalmingTimeoutRequiresAnAvailableCounselorAndAValidSubject()
    {
        var probe = new HskMapEventProbe(2, -99999);
        Assert.That(probe.ObserveCalming(-99999, true, false, false, true), Is.EqualTo(("SKIP", "counselor-incapacitated")));
        Assert.That(probe.ObserveCalming(-99999, false, false, false, true), Is.EqualTo(("SKIP", "subject-no-longer-in-mental-state")));
        Assert.That(probe.ObserveCalming(-99999, false, false, true, true), Is.EqualTo(("FAIL", "attempt-timeout")));
        Assert.That(probe.ObserveCalming(34, true, false, false, true), Is.EqualTo(("PASS", "attempt-observed")));
        Assert.That(probe.ObserveCalming(null, false, false, false, false),
            Is.EqualTo(("SKIP", "subject-mind-state-unavailable")));
    }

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
