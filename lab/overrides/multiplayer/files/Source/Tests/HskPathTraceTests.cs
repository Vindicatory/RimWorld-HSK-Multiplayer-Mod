using Multiplayer.Client.Desyncs;
using NUnit.Framework;

namespace Multiplayer.Tests;

internal sealed class HskPathTraceTests
{
    [Test]
    public void MovementSamplesShowBothPeersEvenWhenOnlyOnePawnIsAboutToEnterItsCell()
    {
        const int divergence = 52582;
        const int pawn = 514;
        var host = new HskJobTraceBuffer();
        var client = new HskJobTraceBuffer();

        if (HskJobTraceBuffer.ShouldSamplePath(divergence, moving: true, remainingCost: 0))
            host.Add(divergence, pawn, "path pawn=514 moving=True cost=0");
        if (HskJobTraceBuffer.ShouldSamplePath(divergence - 2, moving: false, remainingCost: 0))
            client.Add(divergence - 2, pawn, "path pawn=514 moving=False cost=0");

        Assert.That(host.Format(divergence, pawn), Does.Contain("moving=True cost=0"));
        Assert.That(client.Format(divergence, 44408), Does.Contain("moving=False cost=0"));
        Assert.That(HskJobTraceBuffer.ShouldSamplePath(divergence, moving: false, remainingCost: 0), Is.False);
        Assert.That(HskJobTraceBuffer.ShouldSamplePath(divergence, moving: true, remainingCost: 2), Is.False);
    }
}
