using System;
using LiteNetLib;
using Multiplayer.Common;

namespace Multiplayer.Client.Networking;

internal static class HskLiteNetDisconnect
{
    internal static (MpDisconnectReason Reason, byte[] Data) FromTransport(DisconnectReason reason, bool connected)
    {
        if (reason is DisconnectReason.DisconnectPeerCalled or DisconnectReason.RemoteConnectionClose)
            return (MpDisconnectReason.Generic, Array.Empty<byte>());

        return (connected ? MpDisconnectReason.NetFailed : MpDisconnectReason.ConnectingFailed,
            ByteWriter.GetBytes(reason));
    }
}
