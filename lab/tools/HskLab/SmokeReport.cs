using System.Text.RegularExpressions;

namespace HskLab;

internal static class SmokeReport
{
    private static readonly Regex Row = new(@"^HSK_SMOKE (\d+/-?\d+) ([\w.-]+) (RUNNING|PASS|FAIL|SKIP|INCOMPLETE) (\S.*)$", RegexOptions.Compiled);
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
    private sealed record FullCompletion(Result Summary, string? Attempt = null);

    internal static bool IsBrokenSaveReference(string line) =>
        line.StartsWith("Could not resolve reference to object with loadID ", StringComparison.Ordinal) ||
        (line.StartsWith("Object with load ID ", StringComparison.Ordinal) &&
         line.Contains("but is not deep-saved.", StringComparison.Ordinal));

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
        var hostCompletion = ReadFullCompletion(host, prefix);
        var clientCompletion = ReadFullCompletion(client, prefix);
        if (hostCompletion == null || clientCompletion == null ||
            (hostCompletion.Attempt != null && clientCompletion.Attempt != null && hostCompletion.Attempt != clientCompletion.Attempt))
            return null;
        var hostSummary = hostCompletion.Summary;
        var clientSummary = clientCompletion.Summary;
        string report = Quicktest.ReportPath(run, token);
        var offline = Quicktest.Lines(Quicktest.ReadShared(report) ?? "").ToHashSet();
        using var writer = new StringWriter();
        writer.WriteLine($"HSK_FULL {token} Host completion {hostSummary}");
        writer.WriteLine($"HSK_FULL {token} Client completion {clientSummary}");
        foreach (string log in new[] { host, client })
            foreach (string line in Quicktest.Lines(log).Where(line =>
                line.Contains("Desynced after last valid tick", StringComparison.Ordinal) ||
                line.StartsWith($"HSK_FULL {token} desync ", StringComparison.Ordinal) ||
                line.StartsWith($"HSK_FULL {token} archive ", StringComparison.Ordinal) ||
                line.StartsWith($"HSK_FULL {token} rejoin-", StringComparison.Ordinal) ||
                line.StartsWith($"HSK_FULL {token} reused ", StringComparison.Ordinal) ||
                line.StartsWith($"HSK_FULL {token} retry ", StringComparison.Ordinal) ||
                line.StartsWith($"HSK_FULL {token} phase-reviewed ", StringComparison.Ordinal) ||
                line.StartsWith($"HSK_FULL {token} fixture-", StringComparison.Ordinal) ||
                line.StartsWith($"HSK_FULL {token} world-ready ", StringComparison.Ordinal) ||
                line.StartsWith($"HSK_FULL {token} phase-queued ", StringComparison.Ordinal)))
                writer.WriteLine(line);
        string uiPrefix = $"HSK_UI_CHECK {token} ";
        var uiChecks = Quicktest.Lines(host).Where(line => line.StartsWith(uiPrefix, StringComparison.Ordinal)).ToArray();
        foreach (string line in uiChecks)
            writer.WriteLine(line);
        string desyncMarker = $@"(?m)^{prefix} desync ";
        bool failed = offline.Contains("Offline result: FAIL") || hostSummary.Status == "FAIL" || clientSummary.Status == "FAIL" ||
            Regex.IsMatch(host, desyncMarker) || Regex.IsMatch(client, desyncMarker) ||
            uiChecks.Any(line => line.StartsWith(uiPrefix + "FAIL ", StringComparison.Ordinal));
        foreach (var (role, log) in new[] { ("Host", host), ("Client", client) })
        {
            foreach (var error in Quicktest.Lines(log).Where(IsBrokenSaveReference).Distinct())
            {
                writer.WriteLine($"FAIL {role} save reference: {error}");
                failed = true;
            }
        }
        bool pending = (!failed && !offline.Contains("Offline result: PASS")) ||
            hostSummary.Status == "INCOMPLETE" || clientSummary.Status == "INCOMPLETE";
        var attempts = ReadAttempts(host, prefix);
        var peerAttempts = ReadAttempts(client, prefix);
        Dictionary<string, HashSet<string>>? paired = null;
        if (attempts.Count != 0 || peerAttempts.Count != 0)
        {
            paired = new();
            foreach (string phase in new[] { "initial", "rejoin" })
            {
                writer.WriteLine($"=== {phase} ===");
                var (code, passes) = CompareAttempts(token, phase, attempts, peerAttempts, host, client, writer);
                paired.Add(phase, passes);
                failed |= code == 1;
                pending |= code == 2;
            }
        }
        else foreach (string phase in new[] { "initial", "rejoin" })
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
        writer.WriteLine(CoverageSummary(run, token, host, client, paired));
        writer.WriteLine($"Overall result: {(failed ? "FAIL" : pending ? "INCOMPLETE" : "PASS")}");
        File.AppendAllText(report, writer.ToString());
        output.Write(writer.ToString());
        output.WriteLine($"Full Quicktest report: {report}");
        return failed ? 1 : pending ? 2 : 0;
    }

    private static FullCompletion? ReadFullCompletion(string log, string prefix)
    {
        var terminal = Regex.Match(log, $@"(?m)^{prefix} summary (PASS|FAIL|INCOMPLETE) (\S+)\r?$");
        if (terminal.Success)
            return new(new Result(terminal.Groups[1].Value, terminal.Groups[2].Value));

        // A desync or a queued recovery invalidates an earlier phase summary for this peer.
        var events = Regex.Matches(log,
            $@"(?m)^{prefix} (?:attempt (initial|rejoin) (\d+ (\d+/-?\d+))|(?:desync|rejoin-request|phase-queued) [^\r\n]+)\r?$");
        if (events.Count == 0 || events[^1].Groups[1].Value != "rejoin")
            return null;
        var attempt = events[^1];
        string number = attempt.Groups[2].Value.Split(' ')[0];
        if (Regex.IsMatch(log, $@"(?m)^{prefix} review-required rejoin {number}\r?$") &&
            !Regex.IsMatch(log, $@"(?m)^{prefix} phase-reviewed rejoin {number} outstanding=\d+\r?$"))
            return null;
        var smoke = Read(log, attempt.Groups[3].Value);
        return smoke?.Plan != null && smoke.Summary is { } summary
            ? new(new Result(summary.Status, $"rejoin-attempt={attempt.Groups[2].Value.Replace(' ', '@')}"), attempt.Groups[2].Value)
            : null;
    }

    private static Dictionary<(string Phase, int Attempt), string> ReadAttempts(string log, string prefix) =>
        Regex.Matches(log, $@"(?m)^{prefix} attempt (initial|rejoin) (\d+) (\d+/-?\d+)\r?$")
            .GroupBy(m => (m.Groups[1].Value, int.Parse(m.Groups[2].Value)))
            .ToDictionary(group => group.Key, group => group.Last().Groups[3].Value);

    private static (int Code, HashSet<string> Passed) CompareAttempts(string token, string phase,
        Dictionary<(string Phase, int Attempt), string> host, Dictionary<(string Phase, int Attempt), string> client,
        string hostLog, string clientLog, TextWriter output)
    {
        var attempted = new HashSet<string>();
        var passed = new HashSet<string>();
        var final = new Dictionary<string, Result>();
        bool failed = false;
        foreach (var key in host.Keys.Union(client.Keys).Where(key => key.Phase == phase).OrderBy(key => key.Attempt))
        {
            if (!host.TryGetValue(key, out var hostId) || !client.TryGetValue(key, out var clientId) || hostId != clientId)
            {
                output.WriteLine($"FAIL attempt {key.Attempt} does not share a tick and map");
                failed = true;
                continue;
            }
            var a = Read(hostLog, hostId);
            var b = Read(clientLog, clientId);
            if (a?.Plan != b?.Plan)
            {
                output.WriteLine($"FAIL attempt {key.Attempt} has different plans");
                failed = true;
            }
            foreach (string name in (a?.Plan ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
                         .Union((b?.Plan ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)))
            {
                attempted.Add(name);
                var left = a?.Checks.GetValueOrDefault(name);
                var right = b?.Checks.GetValueOrDefault(name);
                if (left?.Status == "FAIL" || right?.Status == "FAIL" || (left != null && right != null && left != right))
                {
                    failed = true;
                    final[name] = new Result("FAIL", $"attempt={key.Attempt} host={left} client={right}");
                    passed.Remove(name);
                }
                else if (left != null && left == right && final.GetValueOrDefault(name)?.Status != "FAIL")
                {
                    final[name] = left;
                    if (left.Status == "PASS") passed.Add(name);
                    else passed.Remove(name);
                }
            }
        }

        bool pending = attempted.Count == 0;
        string marker = $"HSK_FULL {token} retry {phase} ";
        bool retried = hostLog.Contains(marker, StringComparison.Ordinal) && clientLog.Contains(marker, StringComparison.Ordinal);
        foreach (string name in attempted)
        {
            if (!final.TryGetValue(name, out var result))
            {
                output.WriteLine($"PENDING {name}");
                pending = true;
            }
            else
            {
                string status = retried && result.Status == "SKIP" ? "BLOCKED" : result.Status;
                output.WriteLine($"{status} {name} {result.Evidence}");
                pending |= result.Status == "SKIP";
            }
        }
        output.WriteLine($"Phase totals: {final.Values.Count(result => result.Status == "PASS")} passed, {final.Values.Count(result => result.Status == "FAIL")} failed, " +
            $"{final.Values.Count(result => result.Status == "SKIP")} {(retried ? "blocked after retry" : "skipped")}, {attempted.Count - final.Count} missing.");
        return (failed ? 1 : pending ? 2 : 0, passed);
    }

    internal static string CoverageSummary(string run, string token, string host, string client,
        Dictionary<string, HashSet<string>>? paired = null)
    {
        if (paired == null)
        {
            paired = new();
            foreach (string phase in new[] { "initial", "rejoin" })
            {
                var marker = $@"(?m)^HSK_FULL {Regex.Escape(token)} {phase} (\d+/-?\d+)\r?$";
                var h = Regex.Match(host, marker);
                var c = Regex.Match(client, marker);
                if (!h.Success || !c.Success || h.Groups[1].Value != c.Groups[1].Value)
                    return "Player command coverage pending: missing matching phase.";
                var left = Read(host, h.Groups[1].Value);
                var right = Read(client, c.Groups[1].Value);
                paired.Add(phase, left?.Checks.Where(pair => pair.Value.Status == "PASS" &&
                    right?.Checks.GetValueOrDefault(pair.Key) == pair.Value).Select(pair => pair.Key).ToHashSet() ?? new());
            }
        }
        var (registry, current, problem) = ReadCoverage(run, token, paired);
        if (problem != null)
            return $"Player command coverage pending: {problem}.";

        var historical = new HashSet<(string Signature, string? DuplicateId)>();
        string comparison = "";
        string reportPath = Quicktest.ReportPath(run, token);
        DateTime reportedAt = File.Exists(reportPath) ? File.GetLastWriteTimeUtc(reportPath) : DateTime.MaxValue;
        foreach (string report in Directory.EnumerateFiles(run, "TestAll-*.txt")
            .Where(path => File.GetLastWriteTimeUtc(path) <= reportedAt)
            .OrderByDescending(File.GetLastWriteTimeUtc).ThenBy(path => path, StringComparer.Ordinal))
        {
            string priorToken = Path.GetFileNameWithoutExtension(report)[8..];
            if (priorToken == token || ReadReportPasses(report) is not { } passes)
                continue;
            var (priorRegistry, prior, priorProblem) = ReadCoverage(run, priorToken, passes);
            if (priorProblem != null || !registry.Overlaps(priorRegistry))
                continue;
            prior.IntersectWith(registry);
            historical.UnionWith(prior);
            if (comparison.Length == 0 && registry.SetEquals(priorRegistry))
                comparison = $"\nSince {priorToken}: {current.Except(prior).Count()} gained this run, " +
                    $"{prior.Except(current).Count()} not reconfirmed.";
        }
        int firstPasses = current.Except(historical).Count();
        historical.UnionWith(current);
        return $"Player command coverage: {current.Count}/{registry.Count} passed on both peers in both phases; " +
            $"{registry.Count - current.Count} unverified this run.{comparison}\n" +
            $"Historical coverage: {historical.Count}/{registry.Count} ever passed across retained runs; " +
            $"{firstPasses} first confirmed this run; {registry.Count - historical.Count} never confirmed.";
    }

    private static Dictionary<string, HashSet<string>>? ReadReportPasses(string report)
    {
        string? content = Quicktest.ReadShared(report);
        if (content == null)
            return null;
        var phases = new Dictionary<string, HashSet<string>>();
        HashSet<string>? active = null;
        foreach (string line in Quicktest.Lines(content))
        {
            if (line.StartsWith("=== ", StringComparison.Ordinal))
            {
                active = null;
                if (line is "=== initial ===" or "=== rejoin ===")
                {
                    active = new();
                    phases[line[4..^4]] = active;
                }
            }
            else if (line.StartsWith("Player command coverage: ", StringComparison.Ordinal) && phases.Count == 2)
                return phases;
            else if (active != null && line.StartsWith("PASS ", StringComparison.Ordinal))
            {
                int end = line.IndexOf(' ', 5);
                active.Add(end < 0 ? line[5..] : line[5..end]);
            }
        }
        return null;
    }

    // A scenario can pass its state checks without earning paired credit for every registration it exercised.
    internal static HashSet<string> UnverifiedReplayMethods(string run, IEnumerable<FileInfo> newestFirst)
    {
        HashSet<(string Signature, string? DuplicateId)>? remaining = null;
        foreach (var report in newestFirst)
        {
            if (ReadReportPasses(report.FullName) is not { } passes) continue;
            var (registry, verified, problem) = ReadCoverage(run, report.Name[8..^4], passes);
            if (problem != null) continue;
            remaining ??= registry;
            remaining.ExceptWith(verified);
            if (remaining.Count == 0) break;
        }
        var methods = new HashSet<string>(StringComparer.Ordinal);
        if (remaining == null) return methods;
        foreach (var key in remaining)
        {
            // Read the registered target, excluding any serializers later in the signature.
            var target = key.Signature.Split('|').ElementAtOrDefault(5);
            if (target == null) continue;
            int typeEnd = target.IndexOf(',');
            int separator = target.IndexOf("::", StringComparison.Ordinal);
            int arguments = target.IndexOf("<>(", StringComparison.Ordinal);
            if (typeEnd > 0 && separator > typeEnd && arguments > separator)
                methods.Add(target[..typeEnd] + "." + target[(separator + 2)..arguments]);
        }
        return methods;
    }

    private static (HashSet<(string Signature, string? DuplicateId)> Registry,
        HashSet<(string Signature, string? DuplicateId)> Verified, string? Problem) ReadCoverage(string run,
        string token, Dictionary<string, HashSet<string>> paired)
    {
        HashSet<(string Fingerprint, string Id, string Registration)>? registry = null, verified = null;
        foreach (string phase in new[] { "initial", "rejoin" })
        {
            foreach (string role in new[] { "Host", "Client" })
            {
                var content = Quicktest.ReadShared(Path.Combine(run, role, $"HSK-CommandCoverage-{token}-{phase}.tsv"));
                if (content == null) return (new(), new(), "missing peer inventory");
                var rows = Quicktest.Lines(content).Skip(1).Where(line => line.Length > 0)
                    .Select(line => line.Split('\t')).ToArray();
                if (rows.Length == 0 || rows.Any(row => row.Length != 4 || row.Take(3).Any(string.IsNullOrEmpty)))
                    return (new(), new(), "incomplete inventory");
                static (string Fingerprint, string Id, string Registration) Key(string[] row) => (row[0], row[1], row[2]);
                var keys = rows.Select(Key).ToHashSet();
                registry ??= keys;
                if (keys.Count != rows.Length || !registry.SetEquals(keys))
                    return (new(), new(), "registry mismatch");
                var passed = rows.Where(row => paired[phase].Contains(row[3])).Select(Key).ToHashSet();
                if (verified == null) verified = passed;
                else verified.IntersectWith(passed);
            }
        }
        static string Signature((string Fingerprint, string Id, string Registration) command) =>
            command.Registration.StartsWith(command.Id + "|", StringComparison.Ordinal)
                ? command.Registration[(command.Id.Length + 1)..] : command.Registration;
        var duplicates = registry!.GroupBy(Signature).Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
        (string Signature, string? DuplicateId) HistoryKey((string Fingerprint, string Id, string Registration) command)
        {
            string signature = Signature(command);
            return (signature, duplicates.Contains(signature) ? command.Id : null);
        }
        return (registry!.Select(HistoryKey).ToHashSet(), verified!.Select(HistoryKey).ToHashSet(), null);
    }
}
