using System;
using System.Collections.Generic;

namespace Multiplayer.Common;

public static class ScheduledCommandBatch
{
    public static bool Run<T>(int tick, int tickUntil, IEnumerable<T> tickables,
        Func<T, Queue<ScheduledCommand>> pending, Action<T, ScheduledCommand> execute, Func<bool> shouldYield)
    {
        if (tick >= tickUntil)
            return false;

        foreach (var tickable in tickables)
        {
            var commands = pending(tickable);
            while (commands.Count > 0 && commands.Peek().ticks == tick)
            {
                execute(tickable, commands.Dequeue());
                if (shouldYield())
                    return true;
            }
        }
        return false;
    }
}
