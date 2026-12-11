using Multiplayer.Client.Desyncs;
using NUnit.Framework;

namespace Multiplayer.Tests;

internal sealed class HskTraceDifferenceTests
{
    [Test]
    public void AnExtraAttackOrderPointsToTheExtraTraceInsteadOfTheLastMatchingTrace()
    {
        int[] host = { 118954625, 118954625 };
        int[] client = { 118954625, 118954625, 118954625 };

        Assert.That(HskTraceDifference.FirstIndex(host, client), Is.EqualTo(2));
        Assert.That(HskTraceDifference.FirstIndex(client, host), Is.EqualTo(2));
        Assert.That(HskTraceDifference.FirstIndex(host, host), Is.EqualTo(-1));
        Assert.That(HskTraceDifference.FirstIndex(host, new[] { host[0], 0 }), Is.EqualTo(1));
    }
}
