using System;

namespace Multiplayer.Client;

internal static class HskShipCountdown
{
    internal static bool Advance(ref float timeLeft, float tickLength, bool heldForQuicktest)
    {
        if (timeLeft <= 0f || heldForQuicktest)
            return false;

        timeLeft -= tickLength;
        return timeLeft <= 0f;
    }

    internal static void Finish(ref ulong sharedState, Action push, Action pop, Func<ulong> read,
        Action<ulong> write, Action countdownEnded)
    {
        push();
        try
        {
            write(sharedState);
            countdownEnded();
        }
        finally
        {
            sharedState = read();
            pop();
        }
    }
}
