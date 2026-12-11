using Multiplayer.Common;

namespace Multiplayer.Client.AsyncTime;

internal static class HskTimeSpeeds
{
    internal static readonly TimeVote[] Buttons =
        { TimeVote.Paused, TimeVote.Normal, TimeVote.Fast, TimeVote.Superfast, TimeVote.Ultrafast };

    internal static TimeVote? Step(TimeVote? speed, bool faster)
    {
        if (speed is not { } current)
            return null;

        int next = (int)current + (faster ? 1 : -1);
        return next >= 0 && next < Buttons.Length ? Buttons[next] : null;
    }

    internal static TimeVote Cycle(TimeVote speed, bool faster) =>
        Step(speed, faster) ?? (faster ? Buttons[0] : Buttons[Buttons.Length - 1]);
}
