using Multiplayer.Client.Desyncs;

namespace Multiplayer.Tests;

public class TurretTraceBufferTests
{
    [Test]
    public void AttachesDecisionSamplesToTheMatchingReportWithTheStateBeforeEachDecision()
    {
        var pending = new TurretTraceBuffer();
        var opinion = new TurretTraceBuffer();
        var state = new TurretTraceState(new(false, 477, 0, 0), new(true, -1, 30, 22), 126, 889, 7, 11,
            true, false, 42, 12.5f, 150, 3, true);
        var sample = new TurretTraceSample(350, 2, 890, 370, "Turret_KPV", TurretTracePhase.FindTarget, 0xAB, state);
        pending.Add(sample);
        pending.Add(sample with
        {
            Phase = TurretTracePhase.BeginBurst,
            State = state with { WarmupTicks = 0 },
        });

        pending.MoveTo(opinion);

        Assert.That(pending.Format(325), Is.Empty);
        var report = opinion.Format(325);
        Assert.That(report, Does.Contain("opinionStart=325 samples=2 dropped=0"));
        Assert.That(report, Does.Contain("sync=350 map=2 mapTick=890 turret=Turret_KPV#370 phase=FindTarget rng=00000000000000AB"));
        Assert.That(report, Does.Contain("target=thing:477 forced=cell:30,22 operator=126 lastManTick=889 warmup=7 cooldown=11"));
        Assert.That(report, Does.Contain("topRotation=12.5 idleDelay=150 idleTurnTicks=3"));
        Assert.That(report, Does.Contain("phase=BeginBurst rng=00000000000000AB target=thing:477 forced=cell:30,22 operator=126 lastManTick=889 warmup=0"));
    }

    [Test]
    public void KeepsTheNewestSamplesAndReportsWhenEarlierSamplesWereDropped()
    {
        var pending = new TurretTraceBuffer();
        var opinion = new TurretTraceBuffer();
        for (int i = 0; i <= TurretTraceBuffer.Capacity; i++)
            pending.Add(new TurretTraceSample(i, 0, i, 77, "Turret_KPV", TurretTracePhase.Tick, 1, default));
        pending.MoveTo(opinion);
        pending.Add(new TurretTraceSample(TurretTraceBuffer.Capacity + 1, 0, 0, 77, "Turret_KPV", TurretTracePhase.BeginBurst, 1, default));
        pending.MoveTo(opinion);

        string report = opinion.Format(0);

        Assert.That(report, Does.Contain($"samples={TurretTraceBuffer.Capacity} dropped=2"));
        Assert.That(report, Does.Not.Contain("sync=0 map="));
        Assert.That(report, Does.Not.Contain("sync=1 map="));
        Assert.That(report, Does.Contain("sync=2 map="));
        Assert.That(report, Does.Contain($"sync={TurretTraceBuffer.Capacity + 1} map="));
    }
}
