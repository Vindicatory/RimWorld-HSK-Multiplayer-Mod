using System;
using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Client;

internal static class HskBattleXenotypes
{
    internal static T Choose<T>(
        IEnumerable<(T Xenotype, float Weight)> chances, T fallback, Func<T, string> name, float roll)
    {
        var candidates = chances.Where(candidate => candidate.Weight > 0 && !float.IsInfinity(candidate.Weight))
            .OrderBy(candidate => name(candidate.Xenotype), StringComparer.Ordinal).ToArray();
        if (candidates.Length == 0)
            return fallback;

        double remaining = roll * candidates.Sum(candidate => (double)candidate.Weight);
        foreach (var candidate in candidates)
        {
            remaining -= candidate.Weight;
            if (remaining < 0)
                return candidate.Xenotype;
        }
        return candidates[candidates.Length - 1].Xenotype;
    }
}
