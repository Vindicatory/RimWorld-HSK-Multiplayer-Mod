using Multiplayer.Client;
using Multiplayer.Common;

namespace Multiplayer.Tests;

public class QuicktestHandshakeTests
{
    [Test]
    public void OnlyFullQuicktestEnablesTheSecondaryFactionScenario()
    {
        Assert.That(QuicktestHandshake.CreateServerSettings(true).multifaction, Is.True);
        Assert.That(QuicktestHandshake.CreateServerSettings().multifaction, Is.False);
    }

    [Test]
    public void QuicktestMakesAJoinPointWhenJoiningAndKeepsTheHostRunningOnDesync()
    {
        var settings = QuicktestHandshake.CreateServerSettings();
        Assert.That(settings.autoJoinPoint, Is.EqualTo(AutoJoinPointFlags.Join));
    }

    [Test]
    public void QuicktestAllowsGuestFixtureCommandsOnlyOnItsLoopbackServer()
    {
        var settings = QuicktestHandshake.CreateServerSettings();
        Assert.Multiple(() =>
        {
            Assert.That(settings.directAddress, Does.StartWith("127.0.0.1:"));
            Assert.That(settings.direct, Is.True);
            Assert.That(settings.steam || settings.lan, Is.False);
            Assert.That(settings.debugMode, Is.True);
            Assert.That(settings.devModeScope, Is.EqualTo(DevModeScope.Everyone));
            Assert.That(new ServerSettings().devModeScope, Is.EqualTo(DevModeScope.HostOnly));
        });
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
