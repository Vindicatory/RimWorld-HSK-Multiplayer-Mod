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
        ("ce-melee-equipment", new[] { "ce-melee-targeting", "ce-melee-attack-order" }),
        ("ce-melee-attack-order", new[] { "ce-melee-impact" }),
        ("container-open-command", new[] { "container-open-loot" }),
        ("wreck-salvage-designation", new[] { "wreck-salvage-command" }),
        ("wreck-salvage-command", new[] { "wreck-food-loot" }),
        ("snap-out-calm-order", new[] { "snap-out-live-calm-attempt" }),
    };

    internal static string[] Retained(IEnumerable<string> host, IEnumerable<string> client, IEnumerable<string> failed) =>
        host.Intersect(client).Concat(failed).Distinct().OrderBy(name => name, StringComparer.Ordinal).ToArray();

    // These alternatives exercise the same fixture or callback from different peers.
    // Keep the entire family active while any member lacks a paired pass.
    private static readonly string[][] reuseFamilies =
    {
        new[] { "mp-letter-joiner-accept", "mp-letter-joiner-reject" },
        new[] { "mp-letter-visitors-accept", "mp-letter-visitors-reject" },
        new[] { "mp-letter-ransom-accept", "mp-letter-ransom-reject" },
        new[] { "mp-letter-child-emancipate", "mp-letter-child-enslave" },
        new[] { "mp-letter-creep-accept", "mp-letter-creep-arrest", "mp-letter-creep-reject" },
        new[] { "mp-ideo-role-change-menus", "mp-ideo-role-assign-without-confirmation" },
        new[] { "mp-pawn-prisoner-exclusive-interaction", "mp-pawn-prisoner-secondary-interaction" },
        new[] { "mp-pawn-gene-extractor-direct-order", "mp-pawn-gene-extractor-confirm-order" },
        new[] { "mp-pawn-menu-arrest", "mp-pawn-host-arrest", "mp-pawn-menu-capture", "mp-pawn-host-capture",
            "mp-pawn-menu-carried-to-prison-bed", "mp-pawn-client-carried-to-prison-bed" },
        new[] { "mp-pawn-menu-rescue", "mp-pawn-host-rescue", "mp-pawn-menu-carried-to-bed", "mp-pawn-client-carried-to-bed" },
        new[] { "mp-pawn-menu-return-slave", "mp-pawn-host-return-slave" },
        new[] { "mp-pawn-menu-carry-to-casket", "mp-pawn-host-carry-to-casket", "mp-pawn-menu-carried-to-casket", "mp-pawn-client-carried-to-casket" },
        new[] { "mp-pawn-menu-capture-entity", "mp-pawn-host-capture-entity", "mp-pawn-menu-carried-to-platform", "mp-pawn-client-carried-to-platform" },
        new[] { "mp-pawn-drop-carried", "mp-pawn-host-drop-carried" },
    };

    internal static string[] Reusable(IEnumerable<string> passed, IEnumerable<string> independent, IEnumerable<string> isolated)
    {
        var history = new HashSet<string>(passed, StringComparer.Ordinal);
        var scoped = new HashSet<string>(isolated, StringComparer.Ordinal);
        var eligible = new HashSet<string>(independent, StringComparer.Ordinal);
        foreach (var family in reuseFamilies)
        {
            eligible.ExceptWith(family);
            if (family.All(name => scoped.Contains(name) && history.Contains(name)))
                eligible.UnionWith(family);
        }
        return history.Intersect(eligible)
            .Where(name => !dependencies.Any(entry => entry.Setup == name || entry.Tests.Contains(name)))
            .OrderBy(name => name, StringComparer.Ordinal).ToArray();
    }

    internal static bool RunCommand(string name, HashSet<string> retained, HashSet<string> failed) =>
        !failed.Contains(name) && (!retained.Contains(name) || dependencies.Any(entry =>
            entry.Setup == name && entry.Tests.Any(test => RunCommand(test, retained, failed))));

    internal static string FailedSetup(string name, HashSet<string> failed)
    {
        foreach (var entry in dependencies)
        {
            if (!entry.Tests.Contains(name))
                continue;
            if (failed.Contains(entry.Setup))
                return entry.Setup;
            var parent = FailedSetup(entry.Setup, failed);
            if (parent != null)
                return parent;
        }
        return null;
    }
}
