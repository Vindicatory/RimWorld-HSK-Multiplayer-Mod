using System;
using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Client.Patches;

internal static class HskDeterministicCandidates
{
    internal static List<T> Snapshot<T, TKey>(IEnumerable<T> source, Func<T, TKey> key) =>
        source.OrderBy(key).ToList();
}
