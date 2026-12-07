using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Multiplayer.Client;

namespace HskLab;

internal static class QuicktestPassedCases
{
    private const string ProfilePrefix = "Quicktest profile fingerprint: ";
    private static readonly Regex ResultRow = new(@"^(PASS|FAIL|SKIP|PENDING|INCOMPLETE) ([\w.-]+)(?:\s|$)", RegexOptions.Compiled);

    internal static void Prepare(string run, string token, bool skipPassed, TextWriter output)
    {
        try
        {
            string profile = ProfileFingerprint(run);
            File.AppendAllText(Quicktest.ReportPath(run, token), $"{Environment.NewLine}{ProfilePrefix}{profile}{Environment.NewLine}");
            if (!skipPassed) return;

            var candidates = PreviouslyPassed(run, token, profile);
            File.WriteAllLines(Path.Combine(run, HskQuicktestPassPlan.FileName), HskQuicktestPassPlan.Encode(token, candidates));
            string status = candidates.Length == 0 ? "No matching paired passes to reuse. Running the full in-game suite."
                : $"Found {candidates.Length} previously paired scenarios. Quicktest will reuse passes only for independent scenarios.";
            File.AppendAllText(Quicktest.ReportPath(run, token), status + Environment.NewLine);
            output.WriteLine(status);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            output.WriteLine($"Could not prepare Quicktest pass history. {error.Message}");
        }
    }

    internal static string ProfileFingerprint(string run)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var fileHash = SHA256.Create();
        AddFile(Path.Combine(run, "manifest.json"));
        AddFile(Path.Combine(run, "game", "RimWorldWin64_Data", "Managed", "Assembly-CSharp.dll"));
        AddFile(Path.Combine(run, "game", "Mods", "Multiplayer", "1.5", "AssembliesCustom", "Multiplayer.dll"));
        foreach (string role in new[] { "Host", "Client" })
        {
            string config = Path.Combine(run, role, "Config");
            AddFile(Path.Combine(config, "ModsConfig.xml"));
            foreach (string file in Directory.EnumerateFiles(config, "Mod_*.xml").OrderBy(path => path, StringComparer.Ordinal))
                AddFile(file);
        }
        return Convert.ToHexString(hash.GetHashAndReset());

        void AddFile(string path)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(run, path) + "\n"));
            if (!File.Exists(path)) return;
            using var stream = File.OpenRead(path);
            hash.AppendData(fileHash.ComputeHash(stream));
        }
    }

    internal static string[] PreviouslyPassed(string run, string token, string profile)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var passed = new List<string>();
        foreach (var report in new DirectoryInfo(run).EnumerateFiles("TestAll-*.txt")
            .Where(report => report.Name != $"TestAll-{token}.txt")
            .OrderByDescending(report => report.LastWriteTimeUtc).ThenByDescending(report => report.Name, StringComparer.Ordinal))
        {
            var lines = Quicktest.Lines(Quicktest.ReadShared(report.FullName) ?? "").ToArray();
            if (!lines.Contains(ProfilePrefix + profile) ||
                !lines.Any(line => line is "Overall result: PASS" or "Overall result: FAIL" or "Overall result: INCOMPLETE")) continue;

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
                phase[name] = phase.GetValueOrDefault(name, true) && row.Groups[1].Value == "PASS";
            }
            foreach (string name in initial.Keys.Union(rejoin.Keys))
                if (seen.Add(name) && initial.GetValueOrDefault(name) && rejoin.GetValueOrDefault(name))
                    passed.Add(name);
        }
        return passed.OrderBy(name => name, StringComparer.Ordinal).ToArray();
    }
}
