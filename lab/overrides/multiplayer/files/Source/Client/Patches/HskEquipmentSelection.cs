using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Client.Patches;

internal static class HskEquipmentSelection
{
    // Match Verse.GetComp<T>: a subclass is eligible and the first matching component wins.
    internal static T Component<T>(IEnumerable<T> components, Type type, string owner) where T : class =>
        components.FirstOrDefault(type.IsInstanceOfType) ??
        throw new InvalidOperationException($"{owner} has no component assignable to {type.FullName}.");

    internal static T Primary<T>(bool ready, IEnumerable<T> inventory, Func<T, bool> eligible, Func<T, int> id) where T : class =>
        ready && inventory != null ? inventory.Where(eligible).OrderBy(id).FirstOrDefault() : null;

    internal static List<T> ReloadTargets<T>(IEnumerable<T> candidates, Predicate<T> usable, Func<T, int> quantity,
        int minimum) where T : class
    {
        var targets = candidates?.Where(item => item != null && usable(item)).Distinct().ToList();
        return targets is { Count: > 0 } && targets.Sum(quantity) >= minimum ? targets : null;
    }

    internal static bool MatchesReloadTarget<T>(T active, IEnumerable<T> queued, Predicate<T> matches) where T : class =>
        (active != null && matches(active)) || queued?.Any(item => item != null && matches(item)) == true;

    // A drop can merge with ground ammunition before vanilla counts the resulting stack.
    internal static int ReloadCount(int available, int requested) => Math.Min(available, requested);

    internal static int ObservedReloadCount(int remaining, int carriedBefore, int carriedNow, bool hasSpawnedTarget)
    {
        int pickedUp = Math.Max(0, carriedNow - carriedBefore);
        return hasSpawnedTarget || pickedUp > 0 ? remaining + pickedUp : 0;
    }

    internal static bool MatchesPickup<T>(T definition, T requested, int count, int quantity, int jobId, int? previousJob)
        where T : class => definition != null && ReferenceEquals(definition, requested) && count == quantity && jobId != previousJob;

    // CE iterates this newly constructed table when consuming generic slots and choosing excess items.
    internal static void OrderCounts(IDictionary counts, Func<object, string> name)
    {
        if (counts.Count < 2) return;
        var entries = new List<DictionaryEntry>(counts.Count);
        foreach (DictionaryEntry entry in counts) entries.Add(entry);
        var sorted = entries.OrderBy(e => name(e.Key), StringComparer.Ordinal).ToArray();
        if (entries.SequenceEqual(sorted)) return;
        counts.Clear();
        foreach (var entry in sorted) counts.Add(entry.Key, entry.Value);
    }
}
