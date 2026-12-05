using System;
using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Client;

internal sealed class HskFixtureFootprint<T>(Predicate<T> clear, Action<T> prepare = null)
{
    private readonly HashSet<T> reserved = new();

    internal bool TryReserve(IEnumerable<T> cells)
    {
        var footprint = cells.Distinct().ToArray();
        if (footprint.Any(cell => reserved.Contains(cell) || !clear(cell)))
            return false;
        reserved.UnionWith(footprint);
        if (prepare != null)
            foreach (var cell in footprint)
                prepare(cell);
        return true;
    }

    internal static int BuildingArea(int width, int height, bool needsRoom) =>
        needsRoom ? (width + 4) * (height + 4) : width * height + 1;

    // Core SK computes the impact radius from both the occupied size and the drawn size.
    internal static float ImpactRadius(int width, int height, float drawnWidth, float drawnHeight) =>
        2f * Math.Max(Math.Max(width, height), Math.Max(drawnWidth, drawnHeight));
}
