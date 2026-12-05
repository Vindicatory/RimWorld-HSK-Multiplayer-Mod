using System.Text.RegularExpressions;

namespace HskLab;

internal static class SmokeReport
{
    private static readonly Regex Row = new(@"^HSK_SMOKE (\d+/-?\d+) ([\w.-]+) (RUNNING|PASS|FAIL|SKIP|INCOMPLETE) (\S+)$", RegexOptions.Compiled);
    private static readonly string[] Baseline = { "pawns", "buildings", "drug-policy", "wreck-eligibility", "turret-mode", "after-ticks" };
    private sealed record Result(string Status, string Evidence)
    {
        public override string ToString() => $"{Status} {Evidence}";
    }
    private sealed record Smoke(string Id)
    {
        internal string? Plan { get; set; }
        internal Result? Summary { get; set; }
        internal Dictionary<string, Result> Checks { get; } = new();
    }

    internal static int Compare(string run, TextWriter output) => Compare(
        Quicktest.ReadShared(Path.Combine(run, "Host", "Player.log")) ?? "",
        Quicktest.ReadShared(Path.Combine(run, "Client", "Player.log")) ?? "", output);

    internal static int Compare(string hostLog, string clientLog, TextWriter output, string? runId = null, bool requireAll = false)
    {
        var host = Read(hostLog, runId);
        var client = Read(clientLog, runId);
        if (host == null || client == null || host.Id != client.Id)
        {
            output.WriteLine("Waiting for the same smoke run on both peers.");
            return 2;
        }
        if (host.Plan != client.Plan)
        {
            output.WriteLine($"FAIL test plan host={host.Plan} client={client.Plan}");
            return 1;
        }
        if (requireAll && host.Plan == null)
        {
            output.WriteLine("PENDING no declared full-suite test plan");
            return 2;
        }

        bool failed = false, pending = false;
        foreach (var name in host.Plan?.Split(',') ?? Baseline)
        {
            var left = host.Checks.GetValueOrDefault(name);
            var right = client.Checks.GetValueOrDefault(name);
            if (left?.Status == "FAIL" || right?.Status == "FAIL" || (left != null && right != null && left != right))
            {
                output.WriteLine($"FAIL {name} host={left} client={right}");
                failed = true;
            }
            else if (left == null || right == null)
            {
                output.WriteLine($"PENDING {name}");
                pending = true;
            }
            else
            {
                output.WriteLine($"{left.Status} {name} {left.Evidence}");
                pending |= (requireAll && left.Status != "PASS") || (name == "after-ticks" && left.Status == "SKIP");
            }
        }
        if (host.Plan != null)
        {
            failed |= host.Summary?.Status == "FAIL" || client.Summary?.Status == "FAIL";
            pending |= host.Summary?.Status is null or "INCOMPLETE" || client.Summary?.Status is null or "INCOMPLETE";
            output.WriteLine($"Run {host.Id} summary host={host.Summary} client={client.Summary}");
        }
        return failed ? 1 : pending ? 2 : 0;
    }

    private static Smoke? Read(string content, string? runId)
    {
        Smoke? last = null;
        foreach (var line in Quicktest.Lines(content))
        {
            var match = Row.Match(line);
            if (!match.Success)
                continue;
            var id = match.Groups[1].Value;
            if (runId != null && id != runId)
                continue;
            var name = match.Groups[2].Value;
            if (last?.Id != id || name == "begin")
                last = new Smoke(id);
            var result = new Result(match.Groups[3].Value, match.Groups[4].Value);
            switch (name)
            {
                case "begin": last.Plan = result.Evidence; break;
                case "summary": last.Summary = result; break;
                default: last.Checks[name] = result; break;
            }
        }
        return last;
    }

    internal static int? CompleteFull(string run, string token, string host, string client, TextWriter output)
    {
        string prefix = Regex.Escape($"HSK_FULL {token}");
        var hostSummary = Regex.Match(host, $@"(?m)^{prefix} summary (PASS|FAIL|INCOMPLETE) (\S+)\r?$");
        var clientSummary = Regex.Match(client, $@"(?m)^{prefix} summary (PASS|FAIL|INCOMPLETE) (\S+)\r?$");
        if (!hostSummary.Success || !clientSummary.Success)
            return null;
        string report = Quicktest.ReportPath(run, token);
        var offline = Quicktest.Lines(Quicktest.ReadShared(report) ?? "").ToHashSet();
        using var writer = new StringWriter();
        writer.WriteLine(hostSummary.Value.Trim());
        writer.WriteLine(clientSummary.Value.Trim());
        foreach (string log in new[] { host, client })
            if (Quicktest.Lines(log).FirstOrDefault(line => line.Contains("Desynced after last valid tick", StringComparison.Ordinal)) is { } desync)
                writer.WriteLine(desync);
        bool failed = offline.Contains("Offline result: FAIL") || hostSummary.Groups[1].Value == "FAIL" || clientSummary.Groups[1].Value == "FAIL";
        bool pending = (!failed && !offline.Contains("Offline result: PASS")) ||
            hostSummary.Groups[1].Value == "INCOMPLETE" || clientSummary.Groups[1].Value == "INCOMPLETE";
        foreach (string phase in new[] { "initial", "rejoin" })
        {
            writer.WriteLine($"=== {phase} ===");
            string pattern = $@"(?m)^{prefix} {phase} (\d+/-?\d+)\r?$";
            var left = Regex.Match(host, pattern);
            var right = Regex.Match(client, pattern);
            if (!left.Success || !right.Success)
            {
                writer.WriteLine("BLOCKED Missing test phase on one or both peers.");
                pending = true;
            }
            else if (left.Groups[1].Value != right.Groups[1].Value)
            {
                writer.WriteLine("FAIL The peers started this phase at different ticks or on different maps.");
                failed = true;
            }
            else
            {
                int comparison = Compare(host, client, writer, left.Groups[1].Value, requireAll: true);
                failed |= comparison == 1;
                pending |= comparison == 2;
            }
        }
        writer.WriteLine(CoverageSummary(run, token, host, client));
        File.AppendAllText(report, writer.ToString());
        output.Write(writer.ToString());
        output.WriteLine($"Full Quicktest report: {report}");
        return failed ? 1 : pending ? 2 : 0;
    }

    internal static string CoverageSummary(string run, string token, string host, string client)
    {
        HashSet<string>? registry = null, verified = null;
        foreach (string phase in new[] { "initial", "rejoin" })
        {
            var marker = $@"(?m)^HSK_FULL {Regex.Escape(token)} {phase} (\d+/-?\d+)\r?$";
            var h = Regex.Match(host, marker);
            var c = Regex.Match(client, marker);
            if (!h.Success || !c.Success || h.Groups[1].Value != c.Groups[1].Value)
                return "Player command coverage pending: missing matching phase.";
            var left = Read(host, h.Groups[1].Value);
            var right = Read(client, c.Groups[1].Value);
            foreach (string role in new[] { "Host", "Client" })
            {
                var content = Quicktest.ReadShared(Path.Combine(run, role, $"HSK-CommandCoverage-{token}-{phase}.tsv"));
                if (content == null) return "Player command coverage pending: missing peer inventory.";
                var rows = Quicktest.Lines(content).Skip(1).Where(line => line.Length > 0)
                    .Select(line => line.Split('\t')).ToArray();
                if (rows.Length == 0 || rows.Any(row => row.Length != 4 || row[0].Length == 0))
                    return "Player command coverage pending: incomplete inventory.";
                string Key(string[] row) => string.Join("\t", row.Take(3));
                var keys = rows.Select(Key).ToHashSet();
                registry ??= keys;
                if (keys.Count != rows.Length || !registry.SetEquals(keys))
                    return "Player command coverage pending: registry mismatch.";
                var passed = rows.Where(row => left?.Checks.GetValueOrDefault(row[3]) is { Status: "PASS" } check &&
                    right?.Checks.GetValueOrDefault(row[3]) == check).Select(Key).ToHashSet();
                if (verified == null) verified = passed;
                else verified.IntersectWith(passed);
            }
        }
        return $"Player command coverage: {verified!.Count}/{registry!.Count} passed on both peers in both phases; {registry.Count - verified.Count} unverified.";
    }
}
