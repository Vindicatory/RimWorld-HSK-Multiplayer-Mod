using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Client;

internal static class HskFixtureCleanup
{
    internal static void ForgetPawn(IEnumerable<IDictionary> tables, object pawn)
    {
        foreach (var table in tables) table.Remove(pawn);
    }

    internal static T[] NewQuestPawns<T>(IEnumerable<T> pawns, Func<T, int> id, int firstNewId) =>
        pawns.Where(pawn => pawn != null && id(pawn) >= firstNewId)
            .GroupBy(id).OrderBy(group => group.Key).Select(group => group.First()).ToArray();

    internal static T[] TrackedPassengers<THolder, T>(IEnumerable<THolder> holders,
        Func<THolder, IEnumerable<T>> passengers, Func<T, int> id, HashSet<int> fixtureIds) =>
        holders.SelectMany(holder => passengers(holder) ?? Enumerable.Empty<T>())
            .Where(passenger => fixtureIds.Contains(id(passenger)))
            .GroupBy(id).OrderBy(group => group.Key).Select(group => group.First()).ToArray();
}
