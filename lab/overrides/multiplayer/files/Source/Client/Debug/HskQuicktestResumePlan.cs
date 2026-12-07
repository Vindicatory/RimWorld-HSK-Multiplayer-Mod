using System;
using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Client;

internal static class HskQuicktestResumePlan
{
    private static readonly (string Setup, string[] Tests)[] dependencies =
    {
        ("inventory-haul-command", new[] { "inventory-haul-delivery" }),
        ("ce-rifle-unload-reload", new[] { "ce-rifle-magazine-refilled" }),
        ("ce-assign-command", new[] { "ce-turret-burst", "ce-turret-reload" }),
        ("ce-melee-equipment", new[] { "ce-melee-targeting", "ce-melee-attack-order", "ce-melee-impact" }),
        ("ce-melee-attack-order", new[] { "ce-melee-impact" }),
        ("container-open-command", new[] { "container-open-loot" }),
        ("wreck-salvage-designation", new[] { "wreck-salvage-command", "wreck-food-loot" }),
        ("wreck-salvage-command", new[] { "wreck-food-loot" }),
        ("snap-out-calm-order", new[] { "snap-out-live-calm-attempt" }),
    };

    internal static string[] Retained(IEnumerable<string> host, IEnumerable<string> client, IEnumerable<string> failed) =>
        host.Intersect(client).Concat(failed).Distinct().OrderBy(name => name, StringComparer.Ordinal).ToArray();

    internal static string[] Reusable(IEnumerable<string> passed, IEnumerable<string> independent) =>
        passed.Intersect(independent, StringComparer.Ordinal)
            .Where(name => !dependencies.Any(entry => entry.Setup == name || entry.Tests.Contains(name)))
            .OrderBy(name => name, StringComparer.Ordinal).ToArray();

    internal static bool RunCommand(string name, HashSet<string> retained, HashSet<string> failed) =>
        !retained.Contains(name) || (!failed.Contains(name) &&
            dependencies.Any(entry => entry.Setup == name && entry.Tests.Any(test => !retained.Contains(test))));
}
