using System;
using System.Collections.Generic;

namespace Multiplayer.Client;

internal static class HskLetterIdentity
{
    internal static T Resolve<T>(IEnumerable<T> active, IEnumerable<T> archive, int id, Type type, Func<T, int> getId)
        where T : class
    {
        var letter = FindUnique(active, out var ambiguous);
        return letter != null || ambiguous ? letter : FindUnique(archive, out _);

        T FindUnique(IEnumerable<T> letters, out bool duplicate)
        {
            duplicate = false;
            T match = null;
            foreach (var candidate in letters)
            {
                if (candidate?.GetType() != type || getId(candidate) != id)
                    continue;
                if (match != null && !ReferenceEquals(match, candidate))
                {
                    duplicate = true;
                    return null;
                }
                match = candidate;
            }
            return match;
        }
    }
}
