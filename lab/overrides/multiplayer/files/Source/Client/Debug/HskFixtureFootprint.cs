using System;
using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Client;

internal sealed class HskFixtureFootprint<T>(Predicate<T> clear)
{
    private readonly HashSet<T> reserved = new();

    internal bool TryReserve(IEnumerable<T> cells)
    {
        var footprint = cells.ToArray();
        if (footprint.Any(cell => reserved.Contains(cell) || !clear(cell)))
            return false;
        reserved.UnionWith(footprint);
        return true;
    }
}
