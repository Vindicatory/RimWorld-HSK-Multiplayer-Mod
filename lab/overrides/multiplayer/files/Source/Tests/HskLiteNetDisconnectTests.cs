using LiteNetLib;
using Multiplayer.Client.Networking;
using Multiplayer.Common;
using NUnit.Framework;

namespace Multiplayer.Tests;

internal sealed class HskLiteNetDisconnectTests
{
    [TestCase(false, DisconnectReason.ConnectionFailed, MpDisconnectReason.ConnectingFailed)]
    [TestCase(false, DisconnectReason.Timeout, MpDisconnectReason.ConnectingFailed)]
    [TestCase(true, DisconnectReason.Timeout, MpDisconnectReason.NetFailed)]
    public void TransportFailuresRoundTripThroughTheSessionEnumReader(
        bool connected, DisconnectReason transportReason, MpDisconnectReason expectedReason)
    {
        var disconnect = HskLiteNetDisconnect.FromTransport(transportReason, connected);
        Assert.That(disconnect.Reason, Is.EqualTo(expectedReason));
        Assert.That(new ByteReader(disconnect.Data).ReadEnum<DisconnectReason>(), Is.EqualTo(transportReason));
    }

    [TestCase(DisconnectReason.DisconnectPeerCalled)]
    [TestCase(DisconnectReason.RemoteConnectionClose)]
    public void LocalAndRemoteClosureUseTheGenericDisconnectMessage(DisconnectReason transportReason)
    {
        var disconnect = HskLiteNetDisconnect.FromTransport(transportReason, connected: true);
        Assert.That(disconnect.Reason, Is.EqualTo(MpDisconnectReason.Generic));
        Assert.That(disconnect.Data, Is.Empty);
    }
}
