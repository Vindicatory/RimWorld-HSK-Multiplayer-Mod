namespace Multiplayer.Common;

public static class HskRejoinProtocol
{
    public static bool CanRequestRejoin(ConnectionStateEnum state, bool simulating) =>
        state == ConnectionStateEnum.ClientPlaying && !simulating;

    public static bool ShouldIgnoreLoadingTraffic(Packets packet, bool waitingForSnapshot) => packet switch
    {
        // These unreliable updates can overtake the world data. The server sends another update after loading.
        Packets.Server_TimeControl or Packets.Server_KeepAlive or Packets.Server_Cursor => true,
        // Reliable updates from the previous game state can arrive before the snapshot starts.
        Packets.Server_Command or Packets.Server_Chat or Packets.Server_PlayerList or Packets.Server_Selected or
            Packets.Server_Freeze or Packets.Server_PingLocation or Packets.Server_Notification => waitingForSnapshot,
        _ => false,
    };
}
