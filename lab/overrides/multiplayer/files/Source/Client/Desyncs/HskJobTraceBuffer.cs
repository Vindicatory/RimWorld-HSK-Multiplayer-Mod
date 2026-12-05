using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Client.Desyncs;

internal sealed class HskJobTraceBuffer
{
    internal const int Capacity = 2048;
    private readonly Queue<(int Tick, int Pawn, string Line)> samples = new();
    internal int Count => samples.Count;

    internal void Add(int tick, int pawn, string line)
    {
        if (samples.Count == Capacity)
            samples.Dequeue();
        samples.Enqueue((tick, pawn, line));
    }

    internal string Format(int tick, int pawnId)
    {
        var chosen = samples.Where(sample => sample.Tick >= tick - 2 && sample.Tick <= tick + 2).ToArray();
        var earlierStances = samples.Where(sample => sample.Pawn == pawnId && sample.Tick < tick - 2 &&
            sample.Line.Contains(" setStance ")).Reverse().Take(12).Reverse().ToArray();
        if (chosen.Length == 0 && earlierStances.Length == 0)
            return string.Empty;

        var lines = earlierStances.Concat(chosen.Where(sample => sample.Pawn == pawnId))
            .Concat(chosen.Where(sample => sample.Pawn != pawnId && sample.Tick == tick))
            .Concat(chosen.Where(sample => sample.Pawn != pawnId && sample.Tick != tick))
            .Take(180).Select(sample => sample.Line);
        return "\n\n=== Job transitions around the difference ===\n" + string.Join("\n", lines);
    }
}
