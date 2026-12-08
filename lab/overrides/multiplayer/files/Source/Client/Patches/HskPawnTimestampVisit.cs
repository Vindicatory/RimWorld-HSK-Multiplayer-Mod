using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskPawnTimestampVisit
{
    internal static void Visit(ScribeSaver saver, Pawn pawn, int offset)
    {
        if (offset == 0 || pawn.Discarded) return;
        if (pawn.Destroyed)
            saver.DebugOutputFor(new WorldPawnVisit(pawn));
        else
            saver.DebugOutputFor(pawn);
    }

    // Match WorldPawns' deep-save rule for destroyed pawns still tracked by the world.
    // The normal Scribe walk also visits nested trackers used by the timestamp patches.
    private sealed class WorldPawnVisit(Pawn pawn) : IExposable
    {
        public void ExposeData() => Scribe_Deep.Look(ref pawn, true, "pawn");
    }
}
