using System;
using System.Collections.Generic;

namespace Multiplayer.Client.Desyncs;

internal static class HskTraceDifference
{
    internal static int FirstIndex(IReadOnlyList<int> local, IReadOnlyList<int> remote)
    {
        int commonLength = Math.Min(local.Count, remote.Count);
        for (int i = 0; i < commonLength; i++)
            if (local[i] != remote[i])
                return i;

        return local.Count == remote.Count ? -1 : commonLength;
    }
}
