namespace Multiplayer.Client.Desyncs;

internal static class ThingIdTrace
{
    internal static int Hash(int trace, int id, int nextThingId) =>
        unchecked((trace * 397 ^ (id > 0 ? id : 0)) * 397 ^ nextThingId);
}
