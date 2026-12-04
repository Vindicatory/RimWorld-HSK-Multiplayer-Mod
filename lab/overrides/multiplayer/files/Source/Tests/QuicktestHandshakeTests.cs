using Multiplayer.Client;
using Multiplayer.Common;

namespace Multiplayer.Tests;

public class QuicktestHandshakeTests
{
    [Test]
    public void QuicktestMakesAJoinPointWhenJoiningAndKeepsTheHostRunningOnDesync()
    {
        var settings = new ServerSettings { autoJoinPoint = QuicktestHandshake.AutomaticJoinPoints };
        Assert.That(settings.autoJoinPoint, Is.EqualTo(AutoJoinPointFlags.Join));
    }

    [Test]
    public void OnlyTheCurrentHostsSignalAllowsTheClientToJoin()
    {
        string signal = Path.Combine(Path.GetTempPath(), $"Quicktest-{Guid.NewGuid():N}.txt");
        try
        {
            Assert.That(QuicktestHandshake.IsReady(signal, "current"), Is.False);

            QuicktestHandshake.Publish(signal, "previous");
            Assert.That(QuicktestHandshake.IsReady(signal, "current"), Is.False);

            QuicktestHandshake.Publish(signal, "current");
            Assert.That(QuicktestHandshake.IsReady(signal, "current"), Is.True);
        }
        finally
        {
            File.Delete(signal);
        }
    }
}
