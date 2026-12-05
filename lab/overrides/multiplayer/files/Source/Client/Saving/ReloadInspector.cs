using System;
using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Client.Saving;

internal static class ReloadInspector
{
    internal static Type Restore<T>(IEnumerable<T> resolved, Predicate<T> onMap,
        Action<T> select, Type previousTab, Predicate<Type> visible)
    {
        bool selected = false;
        foreach (var item in resolved)
        {
            if (!onMap(item)) continue;
            select(item);
            selected = true;
        }
        return selected && previousTab != null && visible(previousTab) ? previousTab : null;
    }

    internal static bool NeedsThemeLoader(bool reloading, bool cameraExists, bool loaderExists) =>
        !reloading || (cameraExists && !loaderExists);

    internal static bool NeedsThemeApplication(bool initialized, bool savedVanilla, bool changedDuringReload) =>
        initialized && (!savedVanilla || changedDuringReload);

    internal static T ProbeSubject<T>(IEnumerable<T> candidates, Func<T, bool> hasBio, Func<T, int> id) =>
        candidates == null ? default : candidates.Where(hasBio).OrderBy(id).FirstOrDefault();

    internal static bool Reopen<T>(IEnumerable<T> tabs, Type previousTab, Predicate<T> visible, Action<T> open)
    {
        if (tabs == null || previousTab == null) return false;
        foreach (var tab in tabs)
        {
            if (tab.GetType() != previousTab || !visible(tab)) continue;
            open(tab);
            return true;
        }
        return false;
    }
}
