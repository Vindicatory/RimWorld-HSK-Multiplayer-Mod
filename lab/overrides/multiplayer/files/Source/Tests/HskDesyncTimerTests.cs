using System.Diagnostics;
using Multiplayer.Client;
using NUnit.Framework;

namespace Multiplayer.Tests;

internal sealed class HskDesyncTimerTests
{
    [Test]
    public void CountsFromDetectionEvenWhileChatIsClosedAndResetsOnNextDesync()
    {
        long now = 17;
        var timer = new HskDesyncTimer(() => now);
        Assert.That(timer.Label("Russian"), Is.EqualTo("С последнего десинка  --:--:--"));
        timer.Record();
        now += 90061L * Stopwatch.Frequency;
        Assert.That(timer.Label("Russian"), Is.EqualTo("С последнего десинка  25:01:01"));
        timer.Record();
        Assert.That(timer.Label("English"), Is.EqualTo("Time since last desync  00:00:00"));
        now += 65L * Stopwatch.Frequency;
        Assert.That(timer.Label("English"), Does.EndWith("00:01:05"));
        Assert.That(new HskDesyncTimer().Label("English"), Does.EndWith("--:--:--"));
    }
}
