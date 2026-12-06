using System;
using System.Collections.Generic;

namespace Multiplayer.Client.Patches;

internal static class HskPlantingOrders
{
    internal static bool TryAdd<T>(ICollection<T> cells, T cell, int seedCount, Predicate<T> canPlant)
    {
        if (cells.Count >= seedCount || cells.Contains(cell) || !canPlant(cell))
            return false;

        cells.Add(cell);
        return true;
    }
}
