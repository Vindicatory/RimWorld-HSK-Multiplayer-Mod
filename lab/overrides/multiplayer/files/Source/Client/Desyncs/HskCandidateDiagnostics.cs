using System.Collections.Generic;
using System.Linq;
using Verse;

namespace Multiplayer.Client.Desyncs;

internal static class HskCandidateDiagnostics
{
    private const int Limit = 192;

    internal static bool Collecting => Multiplayer.GameComp?.debugMode == true &&
        Multiplayer.game?.sync is { ShouldCollect: true, currentOpinion: not null } &&
        (Multiplayer.Ticking || Multiplayer.ExecutingCmds);

    internal static void Record(string decision, IEnumerable<string> input, IEnumerable<string> ordered) =>
        Observe($"{decision} raw={LoadTickReport.Hash(input)} ordered={LoadTickReport.Hash(ordered)} " +
            $"first=[{string.Join(",", ordered.Take(10))}]");

    internal static void Observe(string observation)
    {
        var opinion = Multiplayer.game.sync.currentOpinion;
        var trace = opinion.candidateChecks ??= new List<string>();
        if (trace.Count == Limit)
            trace.RemoveAt(0);
        trace.Add($"tick={TickPatch.Timer} rng={Rand.StateCompressed:X16} {observation}");
    }

    internal static string Format(List<string> trace) => trace is { Count: > 0 }
        ? "\n\n=== Shared decision candidates ===\n" + string.Join("\n", trace)
        : string.Empty;
}
