using System;
using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Client.Patches;

internal static class SkyRaidToilReference
{
    internal static string Encode(int lordId, int index) => FormattableString.Invariant($"{lordId}/{index}");

    internal static T Resolve<T>(string token, Func<int, List<T>> graph, List<T> legacyGraph) where T : class
    {
        if (token == null) return null;
        var parts = token.Split('/');
        if (parts.Length == 2 && int.TryParse(parts[0], out int id) && int.TryParse(parts[1], out int index))
        {
            var nodes = graph(id);
            return nodes != null && index >= 0 && index < nodes.Count ? nodes[index] : null;
        }
        var matches = legacyGraph?.Where(node => node?.ToString() == token).Take(2).ToList();
        return matches?.Count == 1 ? matches[0] : null;
    }
}
