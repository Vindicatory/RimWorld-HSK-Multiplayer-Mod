using System;
using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Client;

internal static class HskGeneDonor
{
    internal static T Supplement<T>(IEnumerable<T> existing, IEnumerable<T> standalone, Func<T, bool> inherited,
        Func<T, bool> nonArchite) where T : class
    {
        // RimWorld permits different genes to satisfy the two extractor requirements.
        if (existing.Any(inherited) && existing.Any(nonArchite)) return null;
        return standalone.FirstOrDefault(gene => inherited(gene) && nonArchite(gene));
    }
}
