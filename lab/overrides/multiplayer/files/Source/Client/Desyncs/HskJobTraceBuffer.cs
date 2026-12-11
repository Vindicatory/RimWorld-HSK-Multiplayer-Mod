using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Client.Desyncs;

internal sealed class HskJobTraceBuffer
{
    internal const int Capacity = 2048;
    private readonly Queue<(int Tick, int Pawn, string Line)> samples = new();
    private readonly Queue<(int Tick, int Pawn, string Line)> transitions = new();
    internal int Count => samples.Count;

    internal static bool ShouldSamplePath(int tick, bool moving, float remainingCost) =>
        tick % 5 == 0 || (moving && remainingCost <= 1f);

    internal void Add(int tick, int pawn, string line)
    {
        if (samples.Count == Capacity)
            samples.Dequeue();
        samples.Enqueue((tick, pawn, line));
        if (line.Contains(" end pawn=") || line.Contains(" setStance "))
        {
            if (transitions.Count == Capacity) transitions.Dequeue();
            transitions.Enqueue((tick, pawn, line));
        }
    }

    internal string Format(int tick, int pawnId)
    {
        var chosen = samples.Where(sample => sample.Tick >= tick - 2 && sample.Tick <= tick + 2).ToArray();
        var earlierStances = transitions.Where(sample => sample.Pawn == pawnId && sample.Tick < tick - 2 &&
            sample.Line.Contains(" setStance ")).Reverse().Take(12).Reverse().ToArray();
        var changes = transitions.Where(sample => sample.Pawn == pawnId && sample.Tick >= tick - 2 && sample.Tick <= tick + 2).ToArray();
        if (chosen.Length == 0 && earlierStances.Length == 0 && changes.Length == 0)
            return string.Empty;

        var lines = earlierStances.Concat(changes).Concat(chosen.Where(sample => sample.Pawn == pawnId))
            .Concat(chosen.Where(sample => sample.Pawn != pawnId && sample.Tick == tick))
            .Concat(chosen.Where(sample => sample.Pawn != pawnId && sample.Tick != tick))
            .Distinct().Take(180).Select(sample => sample.Line);
        return "\n\n=== Job transitions around the difference ===\n" + string.Join("\n", lines);
    }
}
