using System;
using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Client;

internal enum HskFixtureSurface { Concrete, Soil, Existing, FiringLine, SafetyMargin }

internal sealed class HskFixtureFootprint<T>(Func<T, HskFixtureSurface, bool> clear,
    Action<T, HskFixtureSurface> prepare = null)
{
    private readonly HashSet<T> reserved = new();

    internal bool TryReserve(IEnumerable<T> cells, HskFixtureSurface surface = HskFixtureSurface.Concrete) =>
        TryReserve(cells.Select(cell => (cell, surface)));

    internal bool TryReserve(IEnumerable<(T Cell, HskFixtureSurface Surface)> cells)
    {
        var footprint = cells.Distinct().ToArray();
        if (footprint.Select(site => site.Cell).Distinct().Count() != footprint.Length ||
            footprint.Any(site => !CanReserve(site.Cell, site.Surface)))
            return false;
        reserved.UnionWith(footprint.Select(site => site.Cell));
        if (prepare != null)
            foreach (var (cell, surface) in footprint)
                if (surface != HskFixtureSurface.SafetyMargin)
                    prepare(cell, surface);
        return true;
    }

    internal bool TryReserveFirstRoute(IEnumerable<T> worksite, IEnumerable<T> destinations,
        Func<T, IEnumerable<T>> route, Func<T, IEnumerable<T>> margin, T invalid, out T destination)
    {
        destination = invalid;
        var site = worksite.Distinct().ToArray();
        if (site.Any(cell => !CanReserve(cell, HskFixtureSurface.Concrete))) return false;
        foreach (var candidate in destinations)
        {
            var path = route(candidate).Distinct().ToArray();
            var line = path.Except(site).ToArray();
            if (line.Any(cell => !CanReserve(cell, HskFixtureSurface.FiringLine))) continue;
            var buffer = path.SelectMany(margin).Except(site).Except(line);
            if (!TryReserve(site.Select(cell => (cell, HskFixtureSurface.Concrete))
                .Concat(line.Select(cell => (cell, HskFixtureSurface.FiringLine)))
                .Concat(buffer.Select(cell => (cell, HskFixtureSurface.SafetyMargin))))) continue;
            destination = candidate;
            return true;
        }
        return false;
    }

    internal T[] ReserveSeparatedPair(IEnumerable<T> candidates, HskFixtureSurface surface, Func<T, T, bool> separated)
    {
        var sites = candidates.Where(cell => CanReserve(cell, surface)).ToArray();
        foreach (var first in sites)
            foreach (var second in sites)
                if (separated(first, second) && TryReserve(new[] { first, second }, surface))
                    return new[] { first, second };
        return Array.Empty<T>();
    }

    private bool CanReserve(T cell, HskFixtureSurface surface) => !reserved.Contains(cell) && clear(cell, surface);

    internal T[] ReserveAdjacentPair(IEnumerable<T> sites, Func<T, IEnumerable<T>> neighbors)
    {
        foreach (var site in sites.Where(cell => CanReserve(cell, HskFixtureSurface.Concrete)))
            foreach (var neighbor in neighbors(site))
                if (TryReserve(new[] { site, neighbor }))
                    return new[] { site, neighbor };
        return Array.Empty<T>();
    }

    internal T[] ReserveCluster(IEnumerable<T> site, IEnumerable<T> surroundings, int count)
    {
        var fixedCells = site.ToArray();
        var cells = surroundings.Except(fixedCells).Where(cell => CanReserve(cell, HskFixtureSurface.Soil))
            .Take(count).ToArray();
        return cells.Length == count && TryReserve(fixedCells.Concat(cells), HskFixtureSurface.Soil) ? cells : null;
    }

    // A throne's interaction cell is its seat, inside the building footprint.
    internal static bool UsableAccessCell(bool inside, bool interactionCell, bool passable) =>
        !inside || interactionCell && passable;

    internal static int BuildingArea(int width, int height, bool needsRoom) =>
        needsRoom ? (width + 4) * (height + 4) : width * height + 1;

    // Core SK computes the impact radius from both the occupied size and the drawn size.
    internal static float ImpactRadius(int width, int height, float drawnWidth, float drawnHeight) =>
        2f * Math.Max(Math.Max(width, height), Math.Max(drawnWidth, drawnHeight));

    internal static IEnumerable<T> BurstTargets(IEnumerable<T> cells, Func<T, int> distanceSquared,
        Predicate<T> pointsAway = null) =>
        cells.Select(cell => (Cell: cell, Distance: distanceSquared(cell)))
            .Where(target => target.Distance >= 16)
            .OrderByDescending(target => pointsAway?.Invoke(target.Cell) == true)
            .ThenByDescending(target => target.Distance >= 100)
            .Select(target => target.Cell);

    internal static T FindApparelTarget(IEnumerable<T> cells, float range, Func<T, int> distanceSquared,
        Predicate<T> canHit, T fallback)
    {
        float rangeSquared = range * range;
        foreach (var cell in cells)
        {
            int distance = distanceSquared(cell);
            if (distance >= 9 && distance <= rangeSquared && canHit(cell))
                return cell;
        }
        return fallback;
    }

    internal static T FindJumpTarget(IEnumerable<T> cells, Predicate<T> valid, Func<T, T> orderedDestination, T fallback)
    {
        foreach (var cell in cells)
            if (valid(cell) && EqualityComparer<T>.Default.Equals(orderedDestination(cell), cell))
                return cell;
        return fallback;
    }

    internal static int FindCampTile(int home, int maxDistance, Func<int, IEnumerable<int>> neighbors, Predicate<int> canCamp)
    {
        var visited = new HashSet<int> { home };
        var frontier = new[] { home };
        for (int distance = 1; distance <= maxDistance && frontier.Length > 0; distance++)
        {
            frontier = frontier.SelectMany(neighbors).Where(visited.Add).OrderBy(tile => tile).ToArray();
            foreach (int tile in frontier)
                if (canCamp(tile))
                    return tile;
        }
        return -1;
    }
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
