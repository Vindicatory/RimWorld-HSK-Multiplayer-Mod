using System;

namespace Multiplayer.Client.Patches;

internal static class HskTargetingReplay
{
    internal static void WithCaster<T>(ref T slot, T caster, Action replay)
    {
        // The targeter can hold an unrelated pending selection on this peer.
        var selectedLocally = slot;
        try
        {
            slot = caster;
            replay();
        }
        finally
        {
            slot = selectedLocally;
        }
    }
}
