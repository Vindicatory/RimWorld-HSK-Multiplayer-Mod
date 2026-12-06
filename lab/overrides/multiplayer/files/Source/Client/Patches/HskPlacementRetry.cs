using System;
using System.Collections.Generic;

namespace Multiplayer.Client.Patches;

internal static class HskPlacementRetry
{
    // Each search can scan the entire native radius. Limit the work when a mod rejects every candidate.
    private const int MaxSearches = 8;

    internal delegate bool TryPlace<TCell, TResult>(TCell cell, out TResult result);
    internal delegate bool FindCell<TCell>(Predicate<TCell> validator, out TCell cell);

    internal static bool TryOtherCells<TCell, TResult>(TCell cell, Func<bool> canRetry, Predicate<TCell> validator,
        TryPlace<TCell, TResult> place, FindCell<TCell> find, out TResult result)
    {
        var rejected = new HashSet<TCell> { cell };
        bool Accepts(TCell candidate) => !rejected.Contains(candidate) && validator?.Invoke(candidate) != false;
        result = default;
        for (int search = 0; search < MaxSearches; search++)
        {
            if (!find(Accepts, out cell) || !rejected.Add(cell)) break;
            if (place(cell, out result)) return true;
            if (!canRetry()) break;
        }
        return false;
    }
}
