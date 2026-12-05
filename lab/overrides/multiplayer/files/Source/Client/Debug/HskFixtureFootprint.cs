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

internal sealed class HskFixtureLanding(int startedAt)
{
    internal const int RequiredColonists = 3;
    internal const int QuietTicks = 120;
    internal const int MaximumTicks = 3600;

    internal enum State { Waiting, Ready, Timeout }

    private int? quietSince;

    internal State Observe(int tick, int colonists, int hazards)
    {
        if (colonists < RequiredColonists || hazards > 0)
            quietSince = null;
        else
            quietSince ??= tick;
        if (quietSince is { } since && tick - since >= QuietTicks)
            return State.Ready;
        return tick - startedAt >= MaximumTicks ? State.Timeout : State.Waiting;
    }
}
