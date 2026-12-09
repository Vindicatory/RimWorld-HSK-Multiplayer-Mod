using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Multiplayer.Client;

namespace HskLab;

internal static class Quicktest
{
    private static readonly string[] Roles = { "Host", "Client" };
    private static readonly string[] GameNames = { "RimWorldWin64", "RimWorldWin", "RimWorld" };

    internal static bool IsGameRunning()
    {
        foreach (var name in GameNames)
        {
            var processes = Process.GetProcessesByName(name);
            foreach (var process in processes) process.Dispose();
            if (processes.Length != 0) return true;
        }
        return false;
    }

    internal sealed record GameLaunch(string Game, string Data, string Role, string[] Arguments)
    {
        internal string Log => Path.Combine(Data, "Player.log");
        internal ProcessStartInfo StartInfo() => Program.ProcessInfo(Path.Combine(Game, "RimWorldWin64.exe"), Game, Arguments);
    }

    internal static string RunPath(string root) => Path.Combine(root, ".lab", "r", "HSK-quicktest");

    internal static int StartPrepared(string root, string[] args)
    {
        if (args.Length > 3 || (args.Length == 3 && args[2] != "--connect"))
            throw new ArgumentException("Usage: Start-HSK.cmd [host | client | solo] [run] [--connect for client]");
        var ready = File.Exists(Path.Combine(root, ".lab", "r", "HSK-menu", "manifest.json")) ? "menu" : "ready";
        var options = new LabCommands.Options(new[] { "-Role", args.ElementAtOrDefault(0) ?? "Host",
            "-Run", args.ElementAtOrDefault(1) ?? ready });
        return Launch(options.RunPath(Path.Combine(root, ".lab")), options.Role, args.Length == 3);
    }

    internal static int Launch(string run, string role, bool connect)
    {
        if (connect && role != "Client")
            throw new ArgumentException("-Connect requires -Role Client.");
        var launch = CreateLaunch(run, role, connect);
        QuicktestNativeControls.SetActive(launch.Data, false);
        HskProfileCompatibility.Apply(launch.Game, Path.Combine(launch.Data, "Config"), role);
        RotateLog(launch);
        var process = StartGame(launch);
        Console.WriteLine($"Started {role} (PID {process.Id}). Log: {launch.Log}");
        return 0;
    }

    internal static GameLaunch CreateLaunch(string run, string role, bool connect = false, string? token = null,
        bool full = false, bool skipPassed = false)
    {
        var game = Path.Combine(run, "game");
        var data = Path.Combine(run, role);
        if (!File.Exists(Path.Combine(game, "RimWorldWin64.exe")) || !File.Exists(Path.Combine(data, "Config", "ModsConfig.xml")))
            throw new InvalidOperationException($"Prepared HSK profile or role not found: {data}");
        var args = new List<string>
        {
            $"-savedatafolder={data.Replace('\\', '/')}", $"-username=Lab{role}",
            "-logFile", Path.Combine(data, "Player.log"), "-screen-fullscreen", "0",
            "-screen-width", "1120", "-screen-height", "720",
        };
        if (token != null)
        {
            if (role == "Host")
                args.Add("-quicktest");
            args.Add(role == "Host" ? $"-hsk-lab-autohost={token}" : $"-hsk-lab-autojoin={token}");
            if (full)
                args.Add($"-hsk-lab-test-all={token}");
            if (full && skipPassed && role == "Host")
                args.Add($"-hsk-lab-skip-passed={token}");
        }
        else if (connect)
            args.Add("-connect=127.0.0.1:30502");
        return new GameLaunch(game, data, role, args.ToArray());
    }

    internal static int Run(string root, string[] options, TextWriter? output = null,
        Func<GameLaunch, QuicktestWindows.ProcessIdentity?>? launch = null,
        Func<string, string, string, int>? prepareFull = null)
    {
        output ??= Console.Out;
        bool full = options.Contains("--test-all", StringComparer.OrdinalIgnoreCase);
        bool skipPassed = options.Contains("--skip-passed", StringComparer.OrdinalIgnoreCase);
        if ((skipPassed && !full) || options.Except(new[] { "--test-all", "--skip-passed", "--no-pause" }, StringComparer.OrdinalIgnoreCase).Any())
            throw new ArgumentException("Usage: Start-HSK-Host+Client.cmd [--test-all [--skip-passed]] [--no-pause]");
        bool interactive = !options.Contains("--no-pause", StringComparer.OrdinalIgnoreCase) && !Console.IsInputRedirected;
        string run = RunPath(root);
        var manifest = Path.Combine(run, "manifest.json");
        string? preparedManifest = ReadShared(manifest);
        if (preparedManifest?.Contains("0007-wire-parallel-quicktest.patch", StringComparison.Ordinal) != true)
            throw new InvalidOperationException("Quicktest needs the current Multiplayer build. Run Lab.cmd Build and Prepare -Profile HSK -Run quicktest.");
        if (skipPassed && !preparedManifest.Contains(HskQuicktestPassPlan.SourcePath, StringComparison.Ordinal))
            throw new InvalidOperationException("--skip-passed needs a Quicktest build that supports previous passes. Deploy the current Multiplayer build first.");
        string token = string.Join("-", Enumerable.Range(0, 3).Select(_ => RandomNumberGenerator.GetInt32(32768)));
        var games = Roles.Select(role => CreateLaunch(run, role, token: token, full: full, skipPassed: skipPassed)).ToArray();
        if (full)
        {
            RequirePreviousSessionClosed(run);
            RecoverCompletedFull(run, output);
        }
        foreach (var game in games)
        {
            if (!full) QuicktestNativeControls.SetActive(game.Data, false);
            HskProfileCompatibility.Apply(game.Game, Path.Combine(game.Data, "Config"), game.Role);
        }
        if (full && (prepareFull ?? PrepareFull)(root, run, token) != 0)
            return 1;
        if (full) QuicktestPassedCases.Prepare(run, token, skipPassed, output);
        foreach (var game in games)
        {
            LabCommands.WritePrefs(Path.Combine(game.Data, "Config"), ("fullscreen", "False"), ("screenWidth", "1120"), ("screenHeight", "768"));
            PruneDesyncs(game.Data);
        }
        var processes = new Dictionary<string, QuicktestWindows.ProcessIdentity>();
        foreach (var game in games)
        {
            output.WriteLine(game.Role == "Host" ? "[1/2] Starting the host and generating a Quicktest colony."
                : "[2/2] Starting the client. It will join once the colony is ready.");
            RotateLog(game);
            if ((launch ?? StartGame)(game) is { } identity)
            {
                processes.Add(game.Role, identity);
                RecordIdentity(game, token, identity);
            }
        }
        return Watch(run, token, full, interactive, processes, output);
    }

    private static void PruneDesyncs(string data)
    {
        var directory = new DirectoryInfo(Path.Combine(data, "MpDesyncs"));
        if (!directory.Exists || directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            return;
        try
        {
            foreach (var old in directory.EnumerateFiles("Desync-*.zip")
                         .Where(file => Regex.IsMatch(file.Name, "^Desync-[0-9]+\\.zip$"))
                         .OrderByDescending(file => file.LastWriteTimeUtc).ThenByDescending(file => file.Name).Skip(1))
                old.Delete();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Could not remove old Quicktest reports in {data}. {exception.Message}");
        }
    }

    private static QuicktestWindows.ProcessIdentity StartGame(GameLaunch launch)
    {
        using var process = Process.Start(launch.StartInfo()) ?? throw new InvalidOperationException($"Could not start {launch.Role}.");
        return new QuicktestWindows.ProcessIdentity(process.Id, process.StartTime.ToUniversalTime().Ticks);
    }

    internal static void RecordIdentity(GameLaunch game, string token, QuicktestWindows.ProcessIdentity identity) =>
        File.WriteAllText(Path.Combine(game.Data, "Quicktest-Window.pid"), $"{token} {identity.Id} {identity.StartTicks}");

    private static void RotateLog(GameLaunch launch)
    {
        if (File.Exists(launch.Log))
            File.Copy(launch.Log, Path.Combine(launch.Data, "Player-prev.log"), overwrite: true);
    }

    private static int Watch(string run, string token, bool full, bool interactive,
        Dictionary<string, QuicktestWindows.ProcessIdentity> processes, TextWriter output)
    {
        var placed = new HashSet<string>();
        var clock = Stopwatch.StartNew();
        var keys = new StringBuilder();
        var readyPath = Path.Combine(run, "Quicktest-Ready.txt");
        var rejoinPath = Path.Combine(run, $"Quicktest-Rejoin-{token}.txt");
        var progress = new FullTestProgress();
        var layoutUntil = TimeSpan.FromMinutes(4);
        var nextCheck = TimeSpan.Zero;
        bool ready = false;
        bool timeoutPrinted = false;
        bool clientLoaded = false;
        if (interactive)
            output.WriteLine("Commands: kill to stop all RimWorld processes, exit to close this console.");

        while (true)
        {
            if (interactive && ReadConsole(keys, output))
            {
                if (full)
                    File.AppendAllText(ReportPath(run, token), "BLOCKED Full Quicktest ended from the console." + Environment.NewLine);
                return full ? 2 : 0;
            }
            if (clock.Elapsed < nextCheck || (!full && interactive && ready && clock.Elapsed >= layoutUntil))
            {
                Thread.Sleep(150);
                continue;
            }
            nextCheck = clock.Elapsed + TimeSpan.FromSeconds(1);

            string host = ReadShared(Path.Combine(run, "Host", "Player.log")) ?? "";
            string client = ReadShared(Path.Combine(run, "Client", "Player.log")) ?? "";
            if (!ready && ReadShared(readyPath)?.Trim() == token)
            {
                ready = true;
                placed.Clear();
                layoutUntil = clock.Elapsed + TimeSpan.FromSeconds(30);
                output.WriteLine("Host is ready. The client will join when its menu loads.");
            }
            if (!ready && HasToken(host, "autohost", token) &&
                host.Contains("HSK Lab quicktest could not", StringComparison.Ordinal))
            {
                output.WriteLine($"Quicktest startup failed. Host log: {Path.Combine(run, "Host", "Player.log")}");
                return 1;
            }
            if (!ready && !timeoutPrinted && clock.Elapsed >= TimeSpan.FromMinutes(4))
            {
                output.WriteLine("The host has not reported readiness.");
                timeoutPrinted = true;
                if (!full && !interactive)
                    return 1;
            }

            if (!clientLoaded && HasToken(client, "autojoin", token) &&
                Lines(client).Contains("Game loaded"))
            {
                clientLoaded = true;
                placed.Remove("Client");
            }
            if (clock.Elapsed < layoutUntil)
                foreach (var (role, identity) in processes)
                    if (!placed.Contains(role) && Position(identity, role))
                        placed.Add(role);

            if (full)
            {
                var hostEvidence = FullTestEvidence(run, "Host", token, host);
                var clientEvidence = FullTestEvidence(run, "Client", token, client);
                progress.Observe(clock.Elapsed, CountRows(hostEvidence), CountRows(clientEvidence),
                    ready, clientLoaded, File.GetLastWriteTimeUtc(rejoinPath));
                int? status = CompleteFull(run, token, hostEvidence, clientEvidence, output);
                if (status != null)
                    return status.Value;
                if (progress.TimedOut(clock.Elapsed))
                {
                    var message = $"BLOCKED Full Quicktest reported no progress for 12 minutes. {progress} See both Player.log files.";
                    File.AppendAllText(ReportPath(run, token), message + Environment.NewLine);
                    output.WriteLine(message);
                    return 2;
                }
            }
            else if (!interactive && ready && (processes.Count == 0 || (clientLoaded && placed.Count == 2) || clock.Elapsed >= layoutUntil))
                return 0;

            Thread.Sleep(250);
        }

        int CountRows(string evidence) => Lines(evidence).Count(line =>
            line.StartsWith("HSK_SMOKE ", StringComparison.Ordinal) ||
            line.StartsWith($"HSK_FULL {token} ", StringComparison.Ordinal));
    }

    internal sealed class FullTestProgress
    {
        private int hostRows, clientRows;
        private bool ready, clientLoaded;
        private DateTime rejoinWritten = DateTime.FromFileTimeUtc(0);
        private TimeSpan lastProgress;

        internal void Observe(TimeSpan elapsed, int hostRows, int clientRows, bool ready, bool clientLoaded, DateTime rejoinWritten)
        {
            if (hostRows > this.hostRows || clientRows > this.clientRows || ready && !this.ready ||
                clientLoaded && !this.clientLoaded || rejoinWritten > this.rejoinWritten)
                lastProgress = elapsed;

            this.hostRows = Math.Max(this.hostRows, hostRows);
            this.clientRows = Math.Max(this.clientRows, clientRows);
            this.ready |= ready;
            this.clientLoaded |= clientLoaded;
            if (rejoinWritten > this.rejoinWritten) this.rejoinWritten = rejoinWritten;
        }

        internal bool TimedOut(TimeSpan elapsed) => elapsed - lastProgress >= TimeSpan.FromMinutes(12);

        public override string ToString() => $"Host rows: {hostRows}; client rows: {clientRows}; host ready: {ready}; client loaded: {clientLoaded}.";
    }

    internal static int? RecoverCompletedFull(string run, TextWriter output)
    {
        string? token = ReadShared(Path.Combine(run, "Quicktest-Ready.txt"))?.Trim();
        if (token == null || !Regex.IsMatch(token, @"^\d+-\d+-\d+$"))
            return null;
        var report = ReadShared(ReportPath(run, token));
        if (report == null || Lines(report).Any(line => line.StartsWith("Overall result: ", StringComparison.Ordinal)))
            return null;

        return CompleteFull(run, token, ReadEvidence("Host"), ReadEvidence("Client"), output);

        string ReadEvidence(string role) => FullTestEvidence(run, role, token,
            ReadShared(Path.Combine(run, role, "Player.log")) ?? "");
    }

    private static int? CompleteFull(string run, string token, string hostEvidence, string clientEvidence, TextWriter output)
    {
        int? status = SmokeReport.CompleteFull(run, token, hostEvidence, clientEvidence, output);
        if (status is { } result)
            File.WriteAllText(Path.Combine(run, $"Quicktest-Done-{token}.txt"),
                result == 0 ? "PASS" : result == 1 ? "FAIL" : "INCOMPLETE");
        return status;
    }

    private static bool HasToken(string log, string option, string token) =>
        Regex.IsMatch(log, Regex.Escape($"-hsk-lab-{option}={token}") + @"(?:\s|$)");

    private static bool Position(QuicktestWindows.ProcessIdentity identity, string role)
    {
        try
        {
            using var process = Process.GetProcessById(identity.Id);
            return process.ProcessName.Equals("RimWorldWin64", StringComparison.OrdinalIgnoreCase) &&
                process.StartTime.ToUniversalTime().Ticks == identity.StartTicks &&
                QuicktestWindows.Position((uint)identity.Id, role == "Host");
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static bool ReadConsole(StringBuilder keys, TextWriter output)
    {
        while (Console.KeyAvailable)
        {
            var key = Console.ReadKey(intercept: false);
            if (key.Key == ConsoleKey.Enter)
            {
                if (RunConsoleCommand(keys.ToString(), StopGames, output))
                    return true;
                keys.Clear();
            }
            else if (key.Key == ConsoleKey.Backspace && keys.Length > 0)
                keys.Length--;
            else if (!char.IsControl(key.KeyChar) && keys.Length < 32)
                keys.Append(key.KeyChar);
        }
        return false;
    }

    internal static bool RunConsoleCommand(string command, Func<string[], bool> stop, TextWriter output)
    {
        switch (command.Trim().ToLowerInvariant())
        {
            case "exit": return true;
            case "kill":
                if (!stop(GameNames))
                    return false;
                output.WriteLine("All RimWorld processes stopped.");
                return true;
            case "": return false;
            default:
                output.WriteLine("Commands: kill to stop all RimWorld processes, exit to close this console.");
                return false;
        }
    }

    private static bool StopGames(string[] names)
    {
        bool stopped = true;
        foreach (var name in names)
            foreach (var process in Process.GetProcessesByName(name))
                using (process)
                {
                    try { process.Kill(); }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception exception)
                    {
                        Console.Error.WriteLine($"Could not stop RimWorld process {process.Id}. {exception.Message}");
                        stopped = false;
                    }
                }
        return stopped;
    }

    private static void RequirePreviousSessionClosed(string run)
    {
        var game = Path.GetFullPath(Path.Combine(run, "game", "RimWorldWin64.exe"));
        if (Process.GetProcessesByName("RimWorldWin64").Any(process =>
        {
            using (process)
            {
                try { return string.Equals(process.MainModule?.FileName, game, StringComparison.OrdinalIgnoreCase); }
                catch (System.ComponentModel.Win32Exception) { return false; }
                catch (InvalidOperationException) { return false; }
            }
        }))
            throw new InvalidOperationException("Close the previous Quicktest session before starting the full Quicktest.");
    }

    private static int PrepareFull(string root, string run, string token)
    {
        var manifest = Path.Combine(run, "manifest.json");
        using var json = JsonDocument.Parse(File.ReadAllText(manifest));
        if (!json.RootElement.TryGetProperty("multiplayerSourceFiles", out var files) ||
            !files.EnumerateArray().Any(file => file.GetProperty("path").GetString() == "Source/Client/Debug/HskFullQuicktest.cs"))
            throw new InvalidOperationException("Update the prepared profile to the full Quicktest build.");
        var report = ReportPath(run, token);
        File.WriteAllText(report, $"Quicktest {token}\n");
        QuicktestNativeControls.Install(run);
        File.AppendAllText(report, "Native control fixtures: isolated copies of installed Core definitions for stock turret, mortar and rocketswarm checks.\n");
        var audit = Path.Combine(root, "lab", "tools", "RngAudit");
        var auditDll = Path.Combine(audit, "bin", "Release", "net6.0", "RngAudit.dll");
        if (RunLogged(root, report, "audit build", "build", Path.Combine(audit, "RngAudit.csproj"), "-c", "Release",
                "--nologo", "-m:1", "-p:NuGetAudit=false") != 0 ||
            RunLogged(root, report, "profile preflight", auditDll, "--profile", run, "--preflight") != 0)
        {
            File.AppendAllText(report, "BLOCKED profile preflight.\n");
            Console.WriteLine($"Profile preflight blocked startup. Report: {report}");
            return 1;
        }
        int auditCode = RunLogged(root, report, "mod audit", auditDll, "--profile", run, "--all");
        string nuget = $"-p:RestorePackagesPath={Path.Combine(root, ".lab", "nuget")}";
        int labCode = RunLogged(root, report, "lab tests", "test", Path.Combine(root, "lab", "tests", "HskLab.Tests.csproj"),
            "-c", "Release", "-m:1", "--nologo", nuget, "-p:NuGetAudit=false");
        int mpCode;
        try
        {
            mpCode = new LabCommands(root).Test(args => RunLogged(root, report, "Multiplayer tests", args), requireLocalBuild: true);
        }
        catch (InvalidOperationException exception)
        {
            File.AppendAllText(report, $"FAIL Multiplayer tests: {exception.Message}\n");
            mpCode = 1;
        }
        var result = auditCode == 0 && labCode == 0 && mpCode == 0 ? "PASS" : "FAIL";
        File.AppendAllText(report, $"Offline result: {result}\n");
        Console.WriteLine($"Offline result: {result}. Report: {report}");
        return 0;
    }

    private static int RunLogged(string root, string report, string name, params string[] args)
    {
        Console.WriteLine($"Running {name}");
        using var writer = File.AppendText(report);
        writer.WriteLine($"=== {name} ===");
        var info = Program.ProcessInfo("dotnet.exe", root, args);
        info.RedirectStandardOutput = true;
        info.RedirectStandardError = true;
        using var process = Process.Start(info) ?? throw new InvalidOperationException($"Could not start {name}.");
        object gate = new();
        void Capture(object sender, DataReceivedEventArgs line)
        {
            if (line.Data == null)
                return;
            lock (gate)
            {
                writer.WriteLine(line.Data);
                Console.WriteLine(line.Data);
            }
        }
        process.OutputDataReceived += Capture;
        process.ErrorDataReceived += Capture;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.WaitForExit();
        if (process.ExitCode != 0)
            writer.WriteLine($"FAIL {name} exited with code {process.ExitCode}.");
        return process.ExitCode;
    }

    internal static string ReportPath(string run, string token) => Path.Combine(run, $"TestAll-{token}.txt");

    internal static string FullTestEvidence(string run, string role, string token, string playerLog)
    {
        if (!HasToken(playerLog, role == "Host" ? "autohost" : "autojoin", token) &&
            !Lines(playerLog).Any(line => line.StartsWith($"HSK_FULL {token} ", StringComparison.Ordinal)))
            playerLog = "";
        string? results = ReadShared(Path.Combine(run, role, "Quicktest-Results.txt"));
        if (results == null || !results.StartsWith($"HSK_RESULTS {token}", StringComparison.Ordinal))
            return playerLog;
        int firstBreak = results.IndexOf('\n');
        if (firstBreak < 0 || results[..firstBreak].TrimEnd('\r') != $"HSK_RESULTS {token}")
            return playerLog;
        int lastBreak = results.LastIndexOf('\n');
        string captured = results[(firstBreak + 1)..(lastBreak + 1)];
        if (captured.Length == 0) return playerLog;
        return captured + string.Join('\n', Lines(playerLog).Where(line =>
            line.Contains("Desynced after last valid tick", StringComparison.Ordinal) || SmokeReport.IsBrokenSaveReference(line)));
    }

    internal static string? ReadShared(string path)
    {
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    internal static IEnumerable<string> Lines(string content)
    {
        using var reader = new StringReader(content);
        while (reader.ReadLine() is { } line)
            yield return line;
    }
}
