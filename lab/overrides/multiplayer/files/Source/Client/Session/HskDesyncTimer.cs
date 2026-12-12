using System;
using System.Diagnostics;

namespace Multiplayer.Client;

internal sealed class HskDesyncTimer
{
    private readonly Func<long> timestamp;
    private long? lastDesync;

    internal HskDesyncTimer() : this(Stopwatch.GetTimestamp) { }

    internal HskDesyncTimer(Func<long> timestamp) => this.timestamp = timestamp;

    internal void Record() => lastDesync = timestamp();

    internal string Label(string language)
    {
        string title = language == "Russian" ? "С последнего десинка" : "Time since last desync";
        if (lastDesync is not long start) return title + "  --:--:--";

        long seconds = (timestamp() - start) / Stopwatch.Frequency;
        return $"{title}  {seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00}";
    }
}
