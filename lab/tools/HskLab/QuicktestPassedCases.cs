using System.Text.RegularExpressions;
using Multiplayer.Client;

namespace HskLab;

internal static class QuicktestPassedCases
{
    // These fixtures select concrete overrides at runtime. A prior replay can name the
    // override even while the registry still lacks paired evidence for its base command.
    private static readonly (string Base, string ScenarioPrefix)[] baseCommandCases =
    {
        ("RimWorld.Building_Casket.EjectContents", "mp-grave-eject"),
        ("RimWorld.Building_Casket.EjectContents", "mp-cryptosleep-eject"),
        ("RimWorld.Building_Casket.EjectContents", "mp-ancient-cryptosleep-eject"),
        ("RimWorld.Building_Casket.EjectContents", "mp-crate-eject"),
        ("RimWorld.RoyalTitlePermitWorker_Targeted.OrderForceTarget", "mp-permit-"),
        ("Verse.Area.set_RenamableLabel", "mp-allowed-area-lifecycle"),
        ("Verse.Verb_CastBase.OrderForceTarget", "mp-static-cast-"),
    };
    private const string RefreshMode = "Quicktest pass history: refresh";
    private const string ReuseMode = "Quicktest pass history: reuse";
    private static readonly Regex ResultRow = new(@"^(PASS|FAIL) ([\w.-]+)(?:\s|$)", RegexOptions.Compiled);

    internal static void Prepare(string run, string token, bool skipPassed, TextWriter output)
    {
        try
        {
            string report = Quicktest.ReportPath(run, token);
            File.AppendAllText(report, $"{Environment.NewLine}{(skipPassed ? ReuseMode : RefreshMode)}{Environment.NewLine}");
            if (!skipPassed) return;

            var candidates = PreviouslyPassed(run, token);
            File.WriteAllLines(Path.Combine(run, HskQuicktestPassPlan.FileName), HskQuicktestPassPlan.Encode(token, candidates));
            string status = candidates.Length == 0 ? "No saved paired passes to reuse. Running the full in-game suite."
                : $"Found {candidates.Length} previously paired scenarios eligible for reuse before checking live setup and shared fixtures.";
            File.AppendAllText(report, status + Environment.NewLine);
            output.WriteLine(status);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            output.WriteLine($"Could not prepare Quicktest pass history. {error.Message}");
        }
    }

    internal static string[] PreviouslyPassed(string run, string token)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var passed = new List<string>();
        var reports = new DirectoryInfo(run).EnumerateFiles("TestAll-*.txt")
            .Where(report => report.Name != $"TestAll-{token}.txt")
            .OrderByDescending(report => report.LastWriteTimeUtc).ThenByDescending(report => report.Name, StringComparer.Ordinal).ToArray();
        var missing = SmokeReport.UnverifiedReplayMethods(run, reports);
        var needed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var report in reports)
        {
            var lines = Quicktest.Lines(Quicktest.ReadShared(report.FullName) ?? "").ToArray();
            if (!lines.Any(line => line is "Overall result: PASS" or "Overall result: FAIL" or "Overall result: INCOMPLETE"))
                continue;

            bool refresh = lines.Contains(RefreshMode) || !lines.Any(line =>
                line is ReuseMode or "No matching paired passes to reuse. Running the full in-game suite." ||
                line.StartsWith("Found ", StringComparison.Ordinal) &&
                line.Contains("previously paired scenarios", StringComparison.Ordinal) ||
                line.StartsWith("HSK_FULL ", StringComparison.Ordinal) && line.Contains(" reused ", StringComparison.Ordinal));
            var initial = new Dictionary<string, bool>(StringComparer.Ordinal);
            var rejoin = new Dictionary<string, bool>(StringComparer.Ordinal);
            Dictionary<string, bool>? phase = null;
            foreach (string line in lines)
            {
                if (line.StartsWith("=== ", StringComparison.Ordinal))
                    phase = line == "=== initial ===" ? initial : line == "=== rejoin ===" ? rejoin : null;
                if (phase == null) continue;
                var row = ResultRow.Match(line);
                if (!row.Success) continue;
                string name = row.Groups[2].Value;
                if (missing.Count > 0 && !needed.Contains(name))
                {
                    foreach (string step in line.Split('|'))
                    {
                        int at = step.IndexOf('@');
                        if (at > 0 && missing.Contains(step[..at])) { needed.Add(name); break; }
                    }
                }
                phase[name] = phase.GetValueOrDefault(name, true) && row.Groups[1].Value == "PASS";
            }
            foreach (string name in initial.Keys.Union(rejoin.Keys))
            {
                bool pairedPass = initial.GetValueOrDefault(name) && rejoin.GetValueOrDefault(name);
                bool failed = (initial.TryGetValue(name, out var first) && !first) ||
                    (rejoin.TryGetValue(name, out var second) && !second);
                if (!pairedPass && !(refresh && failed))
                    continue;
                if (seen.Add(name) && pairedPass)
                    passed.Add(name);
            }
        }
        foreach (var (entry, prefix) in baseCommandCases)
            if (missing.Contains(entry))
                needed.UnionWith(passed.Where(name => name.StartsWith(prefix, StringComparison.Ordinal)));
        return passed.Except(needed).OrderBy(name => name, StringComparer.Ordinal).ToArray();
    }
}
