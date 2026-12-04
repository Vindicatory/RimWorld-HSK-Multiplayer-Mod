namespace Multiplayer.Common;

public static class HskRejoinProtocol
{
    public static bool CanRequestRejoin(ConnectionStateEnum state, bool simulating) =>
        state == ConnectionStateEnum.ClientPlaying && !simulating;

    public static bool IsPreSnapshotTraffic(Packets packet) => packet is
        Packets.Server_Command or Packets.Server_TimeControl or Packets.Server_Chat or
        Packets.Server_PlayerList or Packets.Server_KeepAlive or Packets.Server_Cursor or
        Packets.Server_Selected or Packets.Server_Freeze or Packets.Server_PingLocation or Packets.Server_Notification;
}
