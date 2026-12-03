using System.Runtime.InteropServices;
using Multiplayer.Client.Desyncs;

namespace Multiplayer.Tests;

public class QuicktestHangTests
{
    [Test]
    public void SamplesOncePerIntervalAndResetsAfterProgress()
    {
        var gate = new HangSampleGate();

        Assert.That(gate.NextSample(100, 107, 8, 2), Is.Zero);
        Assert.That(gate.NextSample(100, 108, 8, 2), Is.EqualTo(1));
        Assert.That(gate.NextSample(100, 109, 8, 2), Is.Zero);
        Assert.That(gate.NextSample(100, 110, 8, 2), Is.EqualTo(2));
        Assert.That(gate.NextSample(100, 112, 8, 2), Is.EqualTo(3));
        Assert.That(gate.NextSample(100, 120, 8, 2), Is.Zero);
        Assert.That(gate.NextSample(121, 128, 8, 2), Is.Zero);
        Assert.That(gate.NextSample(121, 129, 8, 2), Is.EqualTo(1));
    }

    [Test, Platform("Win")]
    public void CapturesInstructionAndResumesTheSampledThread()
    {
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64)
            Assert.Ignore("The sampler uses the Windows x64 thread context.");

        using var ready = new ManualResetEventSlim();
        using var finish = new ManualResetEventSlim();
        uint threadId = 0;
        var thread = new Thread(() =>
        {
            threadId = WindowsThreadSampler.GetCurrentThreadId();
            ready.Set();
            finish.Wait();
        }) { IsBackground = true };
        thread.Start();

        try
        {
            Assert.That(ready.Wait(TimeSpan.FromSeconds(5)), Is.True);
            using var sampler = new WindowsThreadSampler(threadId);
            var addresses = new long[12];
            Assert.That(sampler.Capture(addresses), Is.GreaterThan(0));
            Assert.That(addresses[0], Is.GreaterThan(0));
        }
        finally
        {
            finish.Set();
            Assert.That(thread.Join(TimeSpan.FromSeconds(5)), Is.True);
        }
    }
}
