using System;
using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Client;

internal static class HskScenarioIsolation
{
    internal static List<string> Restore(IReadOnlyList<(Func<bool> Pending, Action Restore)> actions, int first)
    {
        var errors = new List<string>();
        for (int index = actions.Count - 1; index >= first; index--)
        {
            var action = actions[index];
            try
            {
                if (action.Pending())
                    action.Restore();
            }
            catch (Exception error)
            {
                errors.Add($"restore[{index - first}]:{error.GetType().Name}");
            }
        }

        for (int index = first; index < actions.Count; index++)
        {
            try
            {
                if (actions[index].Pending())
                    errors.Add($"restore[{index - first}]:still-pending");
            }
            catch (Exception error)
            {
                errors.Add($"restore[{index - first}]:verify-{error.GetType().Name}");
            }
        }
        return errors;
    }

    internal static IEnumerable<T> AddedSince<T>(IEnumerable<T> current, HashSet<T> baseline) =>
        current.Where(item => !baseline.Contains(item));
}
