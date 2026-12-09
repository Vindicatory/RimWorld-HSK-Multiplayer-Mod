using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Multiplayer.Client;

internal static class HskReplayCompatibility
{
    internal static bool CanResetFixtureReservation<T>(bool testOwned, T targetMap, T currentMap) where T : class =>
        testOwned && targetMap != null && ReferenceEquals(targetMap, currentMap);

    internal static T OpenFixtureOrCurrent<T>(IEnumerable<T> windows, T fixture, Func<T> current) where T : class =>
        fixture != null && windows.Contains(fixture) ? fixture : current();

    internal static Action NativeOrReplacedControl(Action native, bool disabled, bool replacementAllowsAction, Action registered) =>
        disabled ? null : native ?? (replacementAllowsAction ? registered : null);

    internal static bool SameImplementation(MethodInfo actual, MethodInfo registered) =>
        actual != null && actual.Module == registered.Module && actual.MetadataToken == registered.MetadataToken;

    internal static MethodInfo RitualConfirmation(Type effect, Type target) =>
        effect.GetMethod("ConfirmationDialog", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, new[] { target, typeof(Action) }, null);

    internal static T ResolveAssignment<T>(IEnumerable<T> assigned, int id, Func<T, int> getId) where T : class =>
        assigned.FirstOrDefault(item => item != null && getId(item) == id);

    internal static bool TryGetNewZoneCells<T>(IEnumerable<T> area, Func<T, bool> canDesignate,
        Func<T, bool> occupied, out HashSet<T> cells)
    {
        cells = area.Where(canDesignate).ToHashSet();
        return !cells.Any(occupied);
    }

    internal static bool ZonesMatchCells<T>(ISet<T> expected, IEnumerable<IEnumerable<T>> zones)
    {
        var remaining = new HashSet<T>(expected);
        foreach (var cells in zones)
            foreach (var cell in cells)
                if (!remaining.Remove(cell)) return false;
        return remaining.Count == 0;
    }
}
