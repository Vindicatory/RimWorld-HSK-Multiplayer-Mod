using System;

namespace Multiplayer.Client;

internal static class HskPsycastFixture
{
    internal static bool HeatLimitForOrder(bool current, bool canCast, bool exceedsLimit) =>
        current && (canCast || !exceedsLimit);

    internal static T SelectTarget<T>(T preferred, T alternate, Predicate<T> valid) where T : class
    {
        if (preferred != null && valid(preferred)) return preferred;
        return alternate != null && valid(alternate) ? alternate : null;
    }

    internal static void EnsureLevel(int required, Func<int> current, Action<int> increase)
    {
        if (required <= 0) return;
        if (current() == 0) increase(1);
        int remaining = required - current();
        if (remaining > 0) increase(remaining);
    }
}
