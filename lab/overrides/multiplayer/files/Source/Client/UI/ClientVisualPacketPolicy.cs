using Multiplayer.Common;

namespace Multiplayer.Client;

internal static class ClientVisualPacketPolicy
{
    internal static bool CanSend(ConnectionStateEnum state, bool focused, bool arbiter, bool simulating, bool desynced) =>
        state == ConnectionStateEnum.ClientPlaying && focused && !arbiter && !simulating && !desynced;
}
