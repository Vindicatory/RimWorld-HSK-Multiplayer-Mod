using System;
using System.Collections.Generic;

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
}
