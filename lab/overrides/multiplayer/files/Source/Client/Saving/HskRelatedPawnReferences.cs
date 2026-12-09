using System;
using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Client;

// A reference can precede its owning map, quest or world object in the save.
internal sealed class HskRelatedPawnReferences<T>
{
    private readonly SortedDictionary<int, T> referenced = new();
    private readonly HashSet<int> handledIds = new();
    private readonly HashSet<T> savedOwners = new();
    internal void Reference(int id, T pawn) => referenced[id] = pawn;
    internal void DeepSaved(int id, T pawn)
    {
        handledIds.Add(id);
        savedOwners.Add(pawn);
    }

    internal Dictionary<T, TValue> OwnedEntries<TValue>(Dictionary<T, TValue> entries) =>
        entries?.Where(pair => savedOwners.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value, entries.Comparer);

    internal void Finish(Action<T> write)
    {
        while (referenced.Count != 0)
        {
            var batch = referenced.ToArray();
            referenced.Clear();
            foreach (var (id, pawn) in batch)
                if (handledIds.Add(id)) write(pawn);
        }
    }
}
