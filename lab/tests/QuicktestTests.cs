using System.Diagnostics;
using System.Text.Json;
using System.Xml.Linq;
using NUnit.Framework;

namespace HskLab.Tests;

[Platform("Win")]
public class QuicktestTests
{
    private const string Connected = "LabClient 0 Net client connected";
    private const string Loaded = "Game loaded";
    private const string Desynced = "LabClient 9420 Desynced after last valid tick -1: Wrong random state on map 0";

    private string sandbox = null!;
    private string run = null!;

    [SetUp]
    public void CreateSandbox()
    {
        sandbox = Path.Combine(Path.GetTempPath(), $"Hsk Lab Tests {Guid.NewGuid():N}");
        run = Path.Combine(sandbox, ".lab", "r", "HSK-quicktest");
        Directory.CreateDirectory(sandbox);
        Directory.CreateDirectory(Path.Combine(sandbox, "lab"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Start-HSK-Host+Client.cmd"), Path.Combine(sandbox, "Start-HSK-Host+Client.cmd"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Watch-Quicktest.ps1"), Path.Combine(sandbox, "lab", "Watch-Quicktest.ps1"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "QuicktestWindows.cs"), Path.Combine(sandbox, "lab", "QuicktestWindows.cs"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Test-HSK.cmd"), Path.Combine(sandbox, "lab", "Test-HSK.cmd"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Compare-QuicktestSmoke.ps1"), Path.Combine(sandbox, "lab", "Compare-QuicktestSmoke.ps1"));
    }

    [TearDown]
    public void RemoveSandbox()
    {
        var target = Path.GetFullPath(sandbox);
        var temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        Assert.That(Path.GetDirectoryName(target), Is.EqualTo(temp).IgnoreCase);
        Directory.Delete(target, recursive: true);
    }

    [Test]
    public async Task StartsBothInstancesBeforeReadinessAndSetsWindowPreferences()
    {
        PrepareProfile("Server started.");

        var result = await RunBatch("Start-HSK-Host+Client.cmd --no-pause");

        Assert.That(result.ExitCode, Is.EqualTo(0), result.Output);
        Assert.That(File.ReadAllLines(Path.Combine(sandbox, "started.txt")), Is.EqualTo(new[]
        {
            "host quicktest --quicktest-host",
            "client quicktest --quicktest-client",
        }));
        Assert.That(result.Output, Does.Contain("Host is ready"));
        foreach (var role in new[] { "Host", "Client" })
        {
            var prefs = XElement.Load(Path.Combine(run, role, "Config", "Prefs.xml"));
            Assert.That((string?)prefs.Element("fullscreen"), Is.EqualTo("False"), role);
            Assert.That((string?)prefs.Element("screenWidth"), Is.EqualTo("1120"), role);
            Assert.That((string?)prefs.Element("screenHeight"), Is.EqualTo("768"), role);
        }

        var hostPrefs = XElement.Load(Path.Combine(run, "Host", "Config", "Prefs.xml"));
        Assert.That((string?)hostPrefs.Element("devMode"), Is.EqualTo("True"));
    }

    [TestCase("PASS", "PASS", "PASS", 0)]
    [TestCase("PASS", "SKIP", "PASS", 2)]
    [TestCase("PASS", "PASS", "FAIL", 1)]
    [TestCase("FAIL", "PASS", "PASS", 1)]
    public async Task FullQuicktestRunsOfflineChecksAndRequiresBothCompleteGamePhases(
        string offlineResult, string initialResult, string rejoinResult, int expectedCode)
    {
        PrepareProfile("Server started.");
        WriteFixture("lab/Prepare-QuicktestChecks.ps1", $@"
$ErrorActionPreference = 'Stop'
Set-Content -LiteralPath (Join-Path $env:HSK_LAB_QUICKTEST_RUN ""TestAll-$env:HSK_LAB_TEST_TOKEN.txt"") -Value 'Offline result: {offlineResult}'
");
        WriteFixture("Start-HSK.cmd", $@"
@echo off
if not ""%HSK_LAB_FULL_TEST%""==""1"" exit /b 42
set ""pathBase=%HSK_LAB_QUICKTEST_RUN%""
if /i ""%~1""==""host"" (set ""role=Host"") else set ""role=Client""
set ""log=%pathBase%\%role%\Player.log""
>""%log%"" echo HSK_FULL stale summary FAIL stale-run
>>""%log%"" echo HSK_FULL %HSK_LAB_TEST_TOKEN% initial 40/3
>>""%log%"" echo HSK_SMOKE 40/3 begin RUNNING initial-check
>>""%log%"" echo HSK_SMOKE 40/3 initial-check {initialResult} initial-evidence
>>""%log%"" echo HSK_SMOKE 40/3 summary PASS finished
>>""%log%"" echo HSK_FULL %HSK_LAB_TEST_TOKEN% rejoin 80/3
>>""%log%"" echo HSK_SMOKE 80/3 begin RUNNING rejoin-check
>>""%log%"" echo HSK_SMOKE 80/3 rejoin-check {rejoinResult} rejoin-evidence
>>""%log%"" echo HSK_SMOKE 80/3 summary PASS finished
>>""%log%"" echo HSK_FULL %HSK_LAB_TEST_TOKEN% summary PASS completed
if /i ""%role%""==""Client"" >""%pathBase%\Quicktest-Ready.txt"" echo %HSK_LAB_TEST_TOKEN%
exit /b 0
");

        var result = await RunBatch("Start-HSK-Host+Client.cmd --test-all --no-pause");

        Assert.That(result.ExitCode, Is.EqualTo(expectedCode), result.Output);
        var report = File.ReadAllText(Directory.GetFiles(run, "TestAll-*.txt").Single());
        Assert.That(report, Does.Contain($"Offline result: {offlineResult}").And.Contain("initial-check").And.Contain("rejoin-check"));
        Assert.That(report, Does.Not.Contain("stale-run"));
    }

    [Test]
    public async Task FullQuicktestStopsAtFailedOfflinePreparation()
    {
        PrepareProfile("Server started.");
        WriteFixture("lab/Prepare-QuicktestChecks.ps1", "Write-Output 'Offline check failed'; exit 1");
        WriteFixture("Start-HSK.cmd", "@echo off\r\n>started-game.txt echo Started");

        var result = await RunBatch("Start-HSK-Host+Client.cmd --test-all --no-pause");

        Assert.That(result.ExitCode, Is.EqualTo(1), result.Output);
        Assert.That(result.Output, Does.Contain("Offline check failed"));
        Assert.That(File.Exists(Path.Combine(sandbox, "started-game.txt")), Is.False);
    }

    [TestCase("Host", "-hsk-lab-autohost=123-45-6", false)]
    [TestCase("Client", "-hsk-lab-autojoin=123-45-6", false)]
    [TestCase("Host", "-hsk-lab-autohost=123-45-6", true)]
    [TestCase("Client", "-hsk-lab-autojoin=123-45-6", true)]
    public async Task QuicktestStartRecordsTheProcessItLaunchedForTheRequestedRole(string role, string tokenArgument, bool full)
    {
        PrepareProfile("Server started.");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Start-QuicktestGame.ps1"), Path.Combine(sandbox, "lab", "Start-QuicktestGame.ps1"));
        WriteFixture("start-fixture.ps1", @"
param([string]$Role, [string]$Mode)
$env:HSK_LAB_TEST_TOKEN = '123-45-6'
$env:HSK_LAB_FULL_TEST = $Mode
function Start-Process {
    param([string]$FilePath, [string]$WorkingDirectory, [string[]]$ArgumentList, [switch]$PassThru)
    if (-not $PassThru -or (Split-Path $FilePath -Leaf) -ne 'RimWorldWin64.exe') { throw 'Unexpected process launch' }
    Set-Content -LiteralPath (Join-Path $PSScriptRoot 'args.txt') -Value $ArgumentList
    [pscustomobject]@{ Id = 4824; StartTime = [datetime]::new(638996823234599224, [DateTimeKind]::Utc) }
}
$run = Join-Path $PSScriptRoot '.lab/r/HSK-quicktest'
& (Join-Path $PSScriptRoot 'lab/Start-QuicktestGame.ps1') -GameDirectory (Join-Path $run 'game') -DataDirectory (Join-Path $run $Role) -Role $Role
");

        var result = await RunBatch($"powershell.exe -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File start-fixture.ps1 -Role {role} -Mode {(full ? 1 : 0)}");

        Assert.That(result.ExitCode, Is.EqualTo(0), result.Output);
        var identity = HskLab.QuicktestWindows.ReadIdentity(File.ReadAllText(Path.Combine(run, role, "Quicktest-Window.pid")), "123-45-6");
        Assert.That(identity, Is.Not.Null);
        Assert.That(identity!.Id, Is.EqualTo(4824));
        Assert.That(identity.StartTicks, Is.EqualTo(638996823234599224));
        var arguments = File.ReadAllLines(Path.Combine(sandbox, "args.txt"));
        Assert.That(arguments, Does.Contain(tokenArgument).And.Contain($"-username=Lab{role}"));
        Assert.That(arguments, Does.Contain($"\"-savedatafolder={Path.Combine(run, role).Replace('\\', '/')}\""));
        Assert.That(arguments, Does.Contain($"\"{Path.Combine(run, role, "Player.log")}\""));
        Assert.That(arguments.Contains("-quicktest"), Is.EqualTo(role == "Host"));
        Assert.That(arguments.Contains("-hsk-lab-test-all=123-45-6"), Is.EqualTo(full));
    }

    [Test]
    public async Task KeepsOnlyNewestNumberedDesyncArchivePerRole()
    {
        PrepareProfile("Server started.");
        var older = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        foreach (var role in new[] { "Host", "Client" })
        {
            var reports = Directory.CreateDirectory(Path.Combine(run, role, "MpDesyncs"));
            string oldReport = Path.Combine(reports.FullName, "Desync-99.zip");
            string latestReport = Path.Combine(reports.FullName, "Desync-01.zip");
            File.WriteAllText(oldReport, "older report");
            File.WriteAllText(latestReport, "latest report");
            File.WriteAllText(Path.Combine(reports.FullName, "Desync-notes.zip"), "unrelated archive");
            File.SetLastWriteTimeUtc(oldReport, older);
            File.SetLastWriteTimeUtc(latestReport, older.AddDays(1));
        }

        var result = await RunBatch("Start-HSK-Host+Client.cmd --no-pause");

        Assert.That(result.ExitCode, Is.EqualTo(0), result.Output);
        foreach (var role in new[] { "Host", "Client" })
        {
            var remaining = Directory.GetFiles(Path.Combine(run, role, "MpDesyncs")).Select(Path.GetFileName);
            Assert.That(remaining, Is.EquivalentTo(new[] { "Desync-01.zip", "Desync-notes.zip" }), role);
        }
    }

    [Test]
    public async Task PrepareExcludesRocketManFromMultiplayerAndKeepsItInSolo()
    {
        File.Copy(Path.Combine(AppContext.BaseDirectory, "lab.ps1"), Path.Combine(sandbox, "lab", "lab.ps1"));

        WriteFixture("fixture-game/Version.txt", "1.5.4409 rev1118");
        WriteFixture("fixture-game/RimWorldWin64_Data/Managed/Assembly-CSharp.dll", "assembly placeholder");
        WriteFixture(".lab/mp-release/Multiplayer/1.5/AssembliesCustom/Multiplayer.dll", "assembly placeholder");
        WriteFixture("fixture-hsk/Config/Prefs.xml", "<PrefsData/>");
        WriteFixture("fixture-hsk/Mods/Harmony/About/About.xml", "<ModMetaData><packageId>brrainz.harmony</packageId></ModMetaData>");
        WriteFixture("fixture-hsk/Mods/RocketMan/About/About.xml", "<ModMetaData><packageId>Krkr.RocketMan</packageId></ModMetaData>");
        WriteFixture("fixture-hsk/ModsConfig.xml", "<ModsConfigData><version/><activeMods><li>brrainz.harmony</li><li>ludeon.rimworld</li><li>Krkr.RocketMan</li></activeMods></ModsConfigData>");

        var result = await RunBatch("pwsh.exe -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File lab\\lab.ps1 -Action Prepare -Run quicktest -GameRoot fixture-game -HskRoot fixture-hsk");

        Assert.That(result.ExitCode, Is.EqualTo(0), result.Output);
        foreach (string role in new[] { "Host", "Client" })
        {
            Assert.That(ReadMods(role), Is.EqualTo(new[] { "brrainz.harmony", "ludeon.rimworld", "rwmt.multiplayer" }));
        }
        Assert.That(ReadMods("Solo"), Is.EqualTo(new[] { "brrainz.harmony", "ludeon.rimworld", "krkr.rocketman" }));
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(run, "manifest.json")));
        Assert.That(manifest.RootElement.GetProperty("multiplayerExcludedMods").EnumerateArray().Select(mod => mod.GetString()),
            Is.EqualTo(new[] { "Krkr.RocketMan" }));
        Assert.That(File.Exists(Path.Combine(run, "game", "Mods", "RocketMan", "About", "About.xml")), Is.True);
    }

    private void WriteFixture(string relativePath, string contents)
    {
        string path = Path.Combine(sandbox, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, contents);
    }

    private string[] ReadMods(string role) => XElement.Load(Path.Combine(run, role, "Config", "ModsConfig.xml"))
        .Element("activeMods")!.Elements("li").Select(mod => mod.Value).ToArray();

    [Test]
    public async Task DoesNotSignalReadinessWhenHostFailsAfterAnEarlierRun()
    {
        PrepareProfile("HSK Lab quicktest could not start its local server.");
        string ready = Path.Combine(run, "Quicktest-Ready.txt");
        File.WriteAllText(ready, "previous-run\r\n");

        var result = await RunBatch("Start-HSK-Host+Client.cmd --no-pause");

        Assert.That(result.ExitCode, Is.EqualTo(1), result.Output);
        Assert.That(result.Output, Does.Contain("Quicktest startup failed"));
        Assert.That(File.ReadAllLines(Path.Combine(sandbox, "started.txt")), Is.EqualTo(new[]
        {
            "host quicktest --quicktest-host",
            "client quicktest --quicktest-client",
        }));
        Assert.That(File.ReadAllText(ready), Is.EqualTo("previous-run\r\n"));
    }

    [Test]
    public async Task KillStopsAllAndOnlyRimWorldProcessesAndClosesTheMonitor()
    {
        WriteFixture("kill-fixture.ps1", @"
            $ErrorActionPreference = 'Stop'
            . .\lab\Watch-Quicktest.ps1
            $script:Stopped = @()
            function Get-Process {
                [CmdletBinding()]
                param([string[]]$Name)
                if (($Name | Sort-Object) -join ',' -ne 'RimWorld,RimWorldWin,RimWorldWin64') { throw 'Unexpected process names' }
                [pscustomobject]@{ Id = 21 }
                [pscustomobject]@{ Id = 26 }
            }
            function Stop-Process {
                [CmdletBinding()]
                param($InputObject, [switch]$Force)
                if (-not $Force) { throw 'Expected force' }
                $script:Stopped += $InputObject.Id
            }
            if ((Invoke-QuicktestCommand 'exit') -ne $true -or $script:Stopped.Count -ne 0) { throw 'Exit should leave the game alone' }
            if ((Invoke-QuicktestCommand 'kill') -ne $true -or ($script:Stopped -join ',') -ne '21,26') { throw 'Kill must stop both games and close the monitor' }
            ");

        var result = await RunBatch("powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File kill-fixture.ps1");

        Assert.That(result.ExitCode, Is.Zero, result.Output);
    }

    [Test]
    public async Task RequiresPreparedProfileBeforeStartingHost()
    {
        PrepareProfile("Server started.");
        File.Delete(Path.Combine(run, "Client", "Config", "ModsConfig.xml"));

        var result = await RunBatch("Start-HSK-Host+Client.cmd --no-pause");

        Assert.That(result.ExitCode, Is.EqualTo(1), result.Output);
        Assert.That(File.Exists(Path.Combine(sandbox, "started.txt")), Is.False);
    }

    [TestCase(null, 2, "log not found")]
    [TestCase("Multiplayer version 0.10.7", 2, "no successful network connection")]
    [TestCase(Connected, 2, "no completed world load")]
    [TestCase(Connected + "\n" + Loaded, 0, "no recorded desyncs")]
    [TestCase(Connected + "\n" + Loaded + "\n" + Desynced, 1, Desynced)]
    [TestCase(Connected + "\n" + Loaded + "\nMultiplayer: Mod mismatch window open (Configs match: False)", 1, "join mismatch")]
    [TestCase(Connected + "\n" + Loaded + "\nFAIL: Multiplayer.Client.Patches.HskWreckSalvagePatch", 1, "startup patch failed")]
    public async Task ChecksQuicktestClientLog(string? logContents, int expectedCode, string expectedOutput)
    {
        if (logContents is not null)
        {
            var client = Directory.CreateDirectory(Path.Combine(run, "Client"));
            File.WriteAllText(Path.Combine(client.FullName, "Player.log"), logContents.Replace("\n", "\r\n") + "\r\n");
        }

        var result = await RunBatch(@"lab\Test-HSK.cmd quicktest");

        Assert.That(result.ExitCode, Is.EqualTo(expectedCode), result.Output);
        Assert.That(result.Output, Does.Contain(expectedOutput));
    }

    [Test]
    public async Task ChecksHostPatchFailuresEvenWhenTheClientLoadedTheGame()
    {
        foreach (var role in new[] { "Host", "Client" })
            Directory.CreateDirectory(Path.Combine(run, role));
        File.WriteAllLines(Path.Combine(run, "Host", "Player.log"), new[] { "FAIL: Multiplayer.Client.Patches.HskWreckSalvagePatch" });
        File.WriteAllLines(Path.Combine(run, "Client", "Player.log"), new[] { Connected, Loaded });

        var result = await RunBatch(@"lab\Test-HSK.cmd quicktest");

        Assert.That(result.ExitCode, Is.EqualTo(1), result.Output);
        Assert.That(result.Output, Does.Contain("startup patch failed").And.Contain(@"Host\Player.log"));
    }

    [TestCase("40/3", "PASS aa", 0, "PASS after-ticks aa")]
    [TestCase("40/3", "PASS bb", 1, "FAIL after-ticks")]
    [TestCase("40/3", "FAIL bad-state", 1, "FAIL after-ticks")]
    [TestCase("40/3", "SKIP map-paused", 1, "FAIL after-ticks")]
    [TestCase("40/3", null, 2, "PENDING after-ticks")]
    [TestCase("41/3", "PASS aa", 2, "Waiting for the same smoke run")]
    public async Task ChecksSmokeLogs(string clientId, string? clientFinal, int expectedCode, string expectedOutput)
    {
        WriteSmokeLog("Host", "40/3", "PASS aa");
        WriteSmokeLog("Client", clientId, clientFinal);
        using var liveLog = File.Open(Path.Combine(run, "Client", "Player.log"), FileMode.Append, FileAccess.Write, FileShare.Read);

        var result = await RunBatch(@"lab\Test-HSK.cmd smoke");

        Assert.That(result.ExitCode, Is.EqualTo(expectedCode), result.Output);
        Assert.That(result.Output, Does.Contain(expectedOutput));
        if (expectedCode == 0)
            Assert.That(result.Output, Does.Contain("SKIP turret-mode"));
    }

    [TestCase("other-check", "PASS bb", "PASS", 0, "summary host=PASS")]
    [TestCase("other-check", "PASS cc", "PASS", 1, "FAIL other-check")]
    [TestCase("after-ticks", "PASS bb", "PASS", 1, "FAIL test plan")]
    [TestCase("other-check", "FAIL multiplayer-desynced", "FAIL", 1, "FAIL other-check")]
    [TestCase("other-check", "PASS bb", null, 2, "summary host=PASS")]
    public async Task ComparesTheDeclaredSmokeRunAndItsFinalSummary(
        string clientCheck, string clientEvidence, string? clientSummary, int expectedCode, string expectedOutput)
    {
        WritePlannedSmokeLog("Host", "other-check", "PASS bb", "PASS");
        WritePlannedSmokeLog("Client", clientCheck, clientEvidence, clientSummary);

        var result = await RunBatch(@"lab\Test-HSK.cmd smoke");

        Assert.That(result.ExitCode, Is.EqualTo(expectedCode), result.Output);
        Assert.That(result.Output, Does.Contain(expectedOutput));
    }

    private void WritePlannedSmokeLog(string role, string check, string evidence, string? summary)
    {
        Directory.CreateDirectory(Path.Combine(run, role));
        var rows = new List<string>
        {
            "HSK_SMOKE 40/3 other-check FAIL stale-result",
            "HSK_SMOKE 40/3 summary FAIL passed=0,failed=1,skipped=0",
            $"HSK_SMOKE 40/3 begin RUNNING {check}",
            $"HSK_SMOKE 40/3 {check} {evidence}",
        };
        if (summary is not null)
            rows.Add($"HSK_SMOKE 40/3 summary {summary} finished");
        File.WriteAllLines(Path.Combine(run, role, "Player.log"), rows);
    }

    private void WriteSmokeLog(string role, string id, string? final)
    {
        Directory.CreateDirectory(Path.Combine(run, role));
        var rows = new List<string>
        {
            "HSK_SMOKE 20/3 after-ticks FAIL stale-result",
            $"HSK_SMOKE {id} pawns PASS aa",
            $"HSK_SMOKE {id} buildings PASS aa",
            $"HSK_SMOKE {id} drug-policy PASS aa",
            $"HSK_SMOKE {id} wreck-eligibility PASS aa",
            $"HSK_SMOKE {id} turret-mode SKIP no-ce-turret",
        };
        if (final is not null)
            rows.Add($"HSK_SMOKE {id} after-ticks {final}");
        File.WriteAllLines(Path.Combine(run, role, "Player.log"), rows);
    }

    private void PrepareProfile(string hostOutcome)
    {
        foreach (var role in new[] { "Host", "Client" })
        {
            var config = Directory.CreateDirectory(Path.Combine(run, role, "Config"));
            File.WriteAllText(Path.Combine(config.FullName, "ModsConfig.xml"), "<ModsConfigData/>");
        }

        File.WriteAllText(Path.Combine(run, "manifest.json"), "{\"patches\": [\"0007-wire-parallel-quicktest.patch\"]}");
        File.WriteAllText(Path.Combine(run, "Host", "Config", "Prefs.xml"), "<PrefsData><fullscreen>True</fullscreen><devMode>True</devMode></PrefsData>");

        // The fake host only becomes ready when the fake client has already started.
        File.WriteAllLines(Path.Combine(sandbox, "Start-HSK.cmd"), new[]
        {
            "@echo off",
            "echo %*>>\"%~dp0started.txt\"",
            "if /i not \"%~1\"==\"host\" goto client",
            "set \"log=%HSK_LAB_QUICKTEST_RUN%\\Host\\Player.log\"",
            ">\"%log%\" echo -hsk-lab-autohost=%HSK_LAB_TEST_TOKEN%",
            $">>\"%log%\" echo {hostOutcome}",
            "exit /b 0",
            ":client",
            $"if \"{hostOutcome}\"==\"Server started.\" >\"%HSK_LAB_QUICKTEST_RUN%\\Quicktest-Ready.txt\" echo %HSK_LAB_TEST_TOKEN%",
            "exit /b 0",
        });
    }

    private async Task<(int ExitCode, string Output)> RunBatch(string command)
    {
        var startInfo = new ProcessStartInfo("cmd.exe", $"/d /c call {command}")
        {
            WorkingDirectory = sandbox,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        using var process = Process.Start(startInfo)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }

            throw new TimeoutException($"{command} timed out.{Environment.NewLine}{await stdout}{await stderr}");
        }

        return (process.ExitCode, (await stdout) + (await stderr));
    }
}
