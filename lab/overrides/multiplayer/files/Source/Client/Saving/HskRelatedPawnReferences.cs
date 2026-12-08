using System;
using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Client;

// A reference can precede its owning map, quest or world object in the save.
internal sealed class HskRelatedPawnReferences<T>
{
    private readonly SortedDictionary<int, T> referenced = new();
    private readonly HashSet<int> saved = new();
    internal void Reference(int id, T pawn) => referenced[id] = pawn;
    internal void DeepSaved(int id) => saved.Add(id);

    internal void Finish(Action<T> write)
    {
        while (referenced.Count != 0)
        {
            var batch = referenced.ToArray();
            referenced.Clear();
            foreach (var (id, pawn) in batch)
                if (saved.Add(id)) write(pawn);
        }
    }
}
