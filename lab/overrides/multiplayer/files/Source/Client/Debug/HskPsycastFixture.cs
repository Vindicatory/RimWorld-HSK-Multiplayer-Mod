using System;

namespace Multiplayer.Client;

internal static class HskPsycastFixture
{
    internal static void EnsureLevel(int required, Func<int> current, Action<int> increase)
    {
        if (required <= 0) return;
        if (current() == 0) increase(1);
        int remaining = required - current();
        if (remaining > 0) increase(remaining);
    }
}
