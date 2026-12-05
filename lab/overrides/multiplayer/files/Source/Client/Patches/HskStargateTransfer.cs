using System;
using System.Collections.Generic;

namespace Multiplayer.Client.Patches;

internal static class HskStargateTransfer
{
    internal static bool VerifyCheckpoint(bool dispatched, string expected, Func<string> read)
    {
        if (!dispatched) return false;
        string actual = read();
        if (actual != expected)
            throw new InvalidOperationException($"Stargate checkpoint expected {expected}, got {actual}.");
        return true;
    }

    internal static bool TrySend<T>(List<T> staged, List<T> transit, int faction, ref int owner)
    {
        if (faction < 0 || staged.Count == 0 || transit.Count > 0)
            return false;
        transit.AddRange(staged);
        staged.Clear();
        owner = faction;
        return true;
    }

    internal static int Recall<T>(List<T> transit, int faction, ref int owner, Func<T, bool> place)
    {
        if (faction < 0 || faction != owner)
            return 0;
        int initialCount = transit.Count;
        for (int i = 0; i < transit.Count;)
            if (place(transit[i]))
                transit.RemoveAt(i);
            else
                i++;
        if (transit.Count == 0)
            owner = -1;
        return initialCount - transit.Count;
    }
}
