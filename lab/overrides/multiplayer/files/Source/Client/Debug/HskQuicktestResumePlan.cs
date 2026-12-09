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

    internal static (string[] Outstanding, string[] Paired) Review(
        (string[] Passes, string[] Skips) host, (string[] Passes, string[] Skips) client)
    {
        var outstanding = host.Skips.Union(client.Skips).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        var paired = host.Passes.Intersect(client.Passes).Except(outstanding).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        return (outstanding, paired);
    }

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

    // Keep shared fixtures together. Live combat, hauling and the gate checkpoint need their setup every run.
    internal static string[] ReusableCommands(IEnumerable<string> passed, IEnumerable<string> commands, IEnumerable<string> isolated,
        bool samePhase = false)
    {
        var registered = commands.ToArray();
        var history = new HashSet<string>(passed, StringComparer.Ordinal);
        var eligible = new HashSet<string>(registered, StringComparer.Ordinal);
        // Dispatch and recall consume the checkpoint state. Each phase needs its own paired assertion.
        eligible.RemoveWhere(name => (name.StartsWith("ce-", StringComparison.Ordinal) && !IsLoadoutCase(name)) ||
            name.StartsWith("snap-out-", StringComparison.Ordinal) ||
            (!samePhase && name == "stargate-checkpoint-transfer") ||
            name is "forbid-item-command" or "wreck-designation-command"
                or "mp-session-cleanup" or "mp-jobless-path-cleanup");
        eligible.IntersectWith(Reusable(history, eligible, isolated));
        var groups = registered.GroupBy(SharedFixture).Where(group => group.Key != null)
            .Select(group => group.ToArray()).Concat(reuseFamilies).ToArray();
        int previousCount;
        do
        {
            previousCount = eligible.Count;
            foreach (var family in groups)
                if (!family.All(eligible.Contains)) eligible.ExceptWith(family);
        } while (previousCount != eligible.Count);
        if (samePhase)
        {
            // A live assertion and its setup share one fixture. Keep overlapping chains together.
            var chains = dependencies.Select(entry => entry.Tests.Prepend(entry.Setup).ToArray()).ToArray();
            var complete = chains.SelectMany(chain => chain).Where(history.Contains).ToHashSet();
            int before;
            do
            {
                before = complete.Count;
                foreach (var chain in chains)
                    if (!chain.All(complete.Contains)) complete.ExceptWith(chain);
            } while (before != complete.Count);
            eligible.UnionWith(complete);
        }
        return eligible.OrderBy(name => name, StringComparer.Ordinal).ToArray();
    }

    private static string SharedFixture(string name)
    {
        if (IsLoadoutCase(name)) return "ce-loadouts";
        if (name.StartsWith("Rimatomics.", StringComparison.Ordinal) || name.StartsWith("rimatomics-", StringComparison.Ordinal)) return "rimatomics";
        if (name.StartsWith("DubsBadHygiene.", StringComparison.Ordinal) || name.StartsWith("hygiene-", StringComparison.Ordinal)) return "hygiene";
        if (name.StartsWith("mp-persistent-dialog-", StringComparison.Ordinal)) return "mp-node-tree-";
        if (name is "mp-planting-spots" or "mp-planting-clear-queued-cells") return "planting";
        if (name is "mp-settle-empty-tile" or "mp-settle-existing-map" or "mp-abandon-loaded-settlement") return "mp-caravan-";
        return sharedPrefixes.FirstOrDefault(prefix => name.StartsWith(prefix, StringComparison.Ordinal));
    }

    private static readonly string[] sharedPrefixes = { "hospitality-", "mp-node-tree-", "mp-caravan-", "mp-shuttle-",
        "mp-ship-", "mp-monument-", "mp-bills-", "mp-ritual-", "mp-psychic-ritual-", "mp-genebank-",
        "mp-controls-biosculpter-", "mp-growth-vat-", "mp-target-item-", "mp-mech-control-group-", "mp-ability-queue-" };

    private static bool IsLoadoutCase(string name) => name.StartsWith("ce-loadout-", StringComparison.Ordinal) ||
        name.StartsWith("ce-extended-", StringComparison.Ordinal) || name == "ce-personal-loadout-owners";

    internal static bool RunCommand(string name, HashSet<string> retained, HashSet<string> failed) =>
        !failed.Contains(name) && (!retained.Contains(name) || dependencies.Any(entry =>
            entry.Setup == name && entry.Tests.Any(test => RunCommand(test, retained, failed))));

    internal static bool Scheduled(string name, HashSet<string> reused, HashSet<string> retained, HashSet<string> failed) =>
        !reused.Contains(name) && (name == "mp-session-cleanup" || RunCommand(name, retained, failed));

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
