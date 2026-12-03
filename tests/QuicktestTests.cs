using System.Diagnostics;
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
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Start-HSK-Host+Client.cmd"), Path.Combine(sandbox, "Start-HSK-Host+Client.cmd"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Test-HSK.cmd"), Path.Combine(sandbox, "Test-HSK.cmd"));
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
    public async Task StartsClientAfterHostIsReadyAndSetsWindowPreferences()
    {
        PrepareProfile("Server started.");

        var result = await RunBatch("Start-HSK-Host+Client.cmd --no-pause");

        Assert.That(result.ExitCode, Is.EqualTo(0), result.Output);
        Assert.That(File.ReadAllLines(Path.Combine(sandbox, "started.txt")), Is.EqualTo(new[]
        {
            "host quicktest --quicktest-host",
            "client quicktest --connect",
        }));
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

    [Test]
    public async Task DoesNotStartClientWhenHostReportsFailure()
    {
        PrepareProfile("HSK Lab quicktest could not start its local server.");

        var result = await RunBatch("Start-HSK-Host+Client.cmd --no-pause");

        Assert.That(result.ExitCode, Is.EqualTo(1), result.Output);
        Assert.That(result.Output, Does.Contain("Quicktest startup failed"));
        Assert.That(File.ReadAllLines(Path.Combine(sandbox, "started.txt")), Is.EqualTo(new[] { "host quicktest --quicktest-host" }));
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
    public async Task ChecksQuicktestClientLog(string? logContents, int expectedCode, string expectedOutput)
    {
        if (logContents is not null)
        {
            var client = Directory.CreateDirectory(Path.Combine(run, "Client"));
            File.WriteAllText(Path.Combine(client.FullName, "Player.log"), logContents.Replace("\n", "\r\n") + "\r\n");
        }

        var result = await RunBatch("Test-HSK.cmd quicktest");

        Assert.That(result.ExitCode, Is.EqualTo(expectedCode), result.Output);
        Assert.That(result.Output, Does.Contain(expectedOutput));
    }

    private void PrepareProfile(string hostOutcome)
    {
        foreach (var role in new[] { "Host", "Client" })
        {
            var config = Directory.CreateDirectory(Path.Combine(run, role, "Config"));
            File.WriteAllText(Path.Combine(config.FullName, "ModsConfig.xml"), "<ModsConfigData/>");
        }

        File.WriteAllText(Path.Combine(run, "manifest.json"), "{\"patches\": [\"0002-auto-host-quicktest.patch\"]}");
        File.WriteAllText(Path.Combine(run, "Host", "Config", "Prefs.xml"), "<PrefsData><fullscreen>True</fullscreen><devMode>True</devMode></PrefsData>");

        // Record the calls and supply the host's log without starting RimWorld.
        File.WriteAllLines(Path.Combine(sandbox, "Start-HSK.cmd"), new[]
        {
            "@echo off",
            "echo %*>>\"%~dp0started.txt\"",
            "if /i not \"%~1\"==\"host\" exit /b 0",
            "set \"log=%HSK_LAB_QUICKTEST_RUN%\\Host\\Player.log\"",
            ">\"%log%\" echo -hsk-lab-autohost=%HSK_LAB_TEST_TOKEN%",
            $">>\"%log%\" echo {hostOutcome}",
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
