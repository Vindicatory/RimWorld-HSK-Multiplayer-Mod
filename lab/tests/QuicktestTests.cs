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

    [Test]
    public void CommandCoverageRequiresMatchingAssertionsOnBothPeersInBothPhases()
    {
        const string log = "HSK_FULL 1 initial 10/0\nHSK_SMOKE 10/0 Rimatomics.pool.Toggle PASS same\n" +
            "HSK_FULL 1 rejoin 20/0\nHSK_SMOKE 20/0 Rimatomics.pool.Toggle PASS same";
        string FileFor(string role, string phase) => Path.Combine(run, role, $"HSK-CommandCoverage-1-{phase}.tsv");
        foreach (string role in new[] { "Host", "Client" })
        {
            Directory.CreateDirectory(Path.Combine(run, role));
            foreach (string phase in new[] { "initial", "rejoin" })
                File.WriteAllText(FileFor(role, phase), "header\nabc\t4\tToggle\tRimatomics.pool.Toggle\nabc\t9\tOther\tUnverified\n");
        }
        Assert.That(SmokeReport.CoverageSummary(run, "1", log, log), Does.Contain("1/2"));
        Assert.That(SmokeReport.CoverageSummary(run, "1", log, log.Replace("20/0 Rimatomics.pool.Toggle PASS same",
            "20/0 Rimatomics.pool.Toggle PASS different")), Does.Contain("0/2"));
        File.Delete(FileFor("Client", "rejoin"));
        Assert.That(SmokeReport.CoverageSummary(run, "1", log, log), Does.Contain("pending"));
    }

    [Test]
    public void FullReportFinalizesAnIncompleteLandingWithoutAnyTestPhase()
    {
        const string token = "9";
        Directory.CreateDirectory(run);
        File.WriteAllText(Quicktest.ReportPath(run, token), "Offline result: PASS\n");
        string log = $"HSK_FULL {token} fixture-landing timeout map-tick=3602 colonists=2/3 hazards=0\n" +
            $"HSK_FULL {token} summary INCOMPLETE landing-timeout\n";
        using var output = new StringWriter();

        Assert.That(SmokeReport.CompleteFull(run, token, log, "", output), Is.Null);
        Assert.That(SmokeReport.CompleteFull(run, token, log, log, output), Is.EqualTo(2));
        Assert.That(output.ToString(), Does.Contain("colonists=2/3 hazards=0"));
    }

    [TestCase("Host", "Object with load ID Ideo_11 is referenced (xml node name: primaryIdeo) but is not deep-saved.")]
    [TestCase("Client", "Could not resolve reference to object with loadID Pawn_72 of type Verse.Pawn.")]
    public void FullReportRetainsBrokenSaveReferencesAlongsideBufferedResults(string role, string error)
    {
        const string token = "25";
        Directory.CreateDirectory(Path.Combine(run, role));
        File.WriteAllText(Quicktest.ReportPath(run, token), "Offline result: PASS\n");
        string complete = $"HSK_FULL {token} summary PASS finished\n";
        File.WriteAllText(Path.Combine(run, role, "Quicktest-Results.txt"), $"HSK_RESULTS {token}\n{complete}");
        string evidence = Quicktest.FullTestEvidence(run, role, token, complete + error + "\n" + error);
        Assert.That(Quicktest.FullTestEvidence(run, role, token, "HSK_FULL stale summary PASS finished\n" + error),
            Does.Not.Contain(error));
        using var output = new StringWriter();
        Assert.That(SmokeReport.CompleteFull(run, token, role == "Host" ? evidence : complete,
            role == "Client" ? evidence : complete, output), Is.EqualTo(1));
        Assert.That(output.ToString().Split($"FAIL {role} save reference: {error}"), Has.Length.EqualTo(2));
        Assert.That(output.ToString(), Does.Contain("Overall result: FAIL"));
    }

    [Test]
    public void FullReportCompletesFromBothPeerResultsWhenPlayerLogsAreStillBuffered()
    {
        const string token = "24-8243-24909";
        Directory.CreateDirectory(run);
        File.WriteAllText(Quicktest.ReportPath(run, token), "Offline result: PASS\n");
        string Attempt(string phase, int attempt, int tick) =>
            $"HSK_FULL {token} attempt {phase} {attempt} {tick}/0\n" +
            $"HSK_SMOKE {tick}/0 begin RUNNING haul\nHSK_SMOKE {tick}/0 haul PASS delivered\n" +
            $"HSK_SMOKE {tick}/0 summary PASS passed=1,failed=0,skipped=0\n";
        string initial = Attempt("initial", 0, 742);
        string complete = initial + Attempt("rejoin", 1, 16958);
        string Results(string role)
        {
            Directory.CreateDirectory(Path.Combine(run, role));
            return Path.Combine(run, role, "Quicktest-Results.txt");
        }
        string host = Results("Host"), client = Results("Client");
        File.WriteAllText(host, $"HSK_RESULTS {token}\r\n{complete}");
        File.WriteAllText(client, $"HSK_RESULTS {token}-stale\n{complete}");
        string Read(string role) => Quicktest.FullTestEvidence(run, role, token, initial);
        using var output = new StringWriter();
        Assert.That(SmokeReport.CompleteFull(run, token, Read("Host"), Read("Client"), output), Is.Null);

        string header = $"HSK_RESULTS {token}\n";
        File.WriteAllText(client, header + complete.TrimEnd('\n'));
        Assert.That(SmokeReport.CompleteFull(run, token, Read("Host"), Read("Client"), output), Is.Null);
        File.AppendAllText(client, "\n");
        Assert.That(SmokeReport.CompleteFull(run, token, Read("Host"), Read("Client"), output), Is.Zero);
        Assert.That(output.ToString(), Does.Contain("rejoin-attempt=1@16958/0"));
    }

    [Test]
    public void RecoversPairedResultsAfterTheWatcherTimedOut()
    {
        const string token = "31914-24696-17960";
        Directory.CreateDirectory(run);
        File.WriteAllText(Path.Combine(run, "Quicktest-Ready.txt"), token);
        string report = Quicktest.ReportPath(run, token);
        File.WriteAllText(report, "Offline result: PASS\nQuicktest profile fingerprint: build\nBLOCKED Full Quicktest reported no progress.\n");
        string Phase(string phase, int attempt, int tick) =>
            $"HSK_FULL {token} attempt {phase} {attempt} {tick}/0\n" +
            $"HSK_SMOKE {tick}/0 begin RUNNING haul\nHSK_SMOKE {tick}/0 haul PASS delivered\n" +
            $"HSK_SMOKE {tick}/0 summary PASS passed=1,failed=0,skipped=0\n";
        foreach (string role in new[] { "Host", "Client" })
            Directory.CreateDirectory(Path.Combine(run, role));
        string host = Path.Combine(run, "Host", "Quicktest-Results.txt");
        string client = Path.Combine(run, "Client", "Quicktest-Results.txt");
        string initial = $"HSK_RESULTS {token}\n" + Phase("initial", 0, 720);
        string rejoin = Phase("rejoin", 1, 22844);
        File.WriteAllText(host, initial + rejoin);
        File.WriteAllText(client, initial);
        using var output = new StringWriter();

        Assert.That(Quicktest.RecoverCompletedFull(run, output), Is.Null);
        File.AppendAllText(client, rejoin);
        Assert.That(Quicktest.RecoverCompletedFull(run, output), Is.Zero);
        Assert.That(File.ReadAllText(Path.Combine(run, $"Quicktest-Done-{token}.txt")), Is.EqualTo("PASS"));
        Assert.That(QuicktestPassedCases.PreviouslyPassed(run, "next"), Is.EqualTo(new[] { "haul" }));
        Assert.That(Quicktest.RecoverCompletedFull(run, output), Is.Null);
    }

    [Test]
    public void ReadinessAndRejoinExtendTheDeadlineAndPeerProgressIsIndependent()
    {
        var progress = new Quicktest.FullTestProgress();
        var none = DateTime.FromFileTimeUtc(0);
        var rejoin = new DateTime(2026, 12, 8, 0, 0, 41, DateTimeKind.Utc);
        TimeSpan Minute(int value) => TimeSpan.FromMinutes(value);

        progress.Observe(Minute(3), 0, 0, true, false, none);
        Assert.That(progress.TimedOut(Minute(14)), Is.False);
        progress.Observe(Minute(11), 0, 0, true, true, rejoin);
        Assert.That(progress.TimedOut(Minute(22)), Is.False);
        progress.Observe(Minute(20), 100, 50, true, true, rejoin);
        progress.Observe(Minute(29), 0, 55, true, true, none);
        Assert.That(progress.TimedOut(Minute(39)), Is.False);
        progress.Observe(Minute(40), 100, 55, true, true, rejoin);
        Assert.That(progress.TimedOut(Minute(41)), Is.True);
    }

    [Test]
    public void PreviousLogsCannotSeedProgressOrAddDesyncsToTheCurrentRun()
    {
        const string token = "3-4-5";
        string stale = "Command line arguments: -hsk-lab-autohost=1-2-3\n" +
            string.Concat(Enumerable.Repeat("HSK_SMOKE 720/0 haul PASS delivered\n", 1145)) +
            Desynced + "\n";
        var directory = Directory.CreateDirectory(Path.Combine(run, "Host"));

        Assert.That(Quicktest.FullTestEvidence(run, "Host", token, stale), Is.Empty);

        string current = $"HSK_FULL {token} attempt initial 0 720/0\nHSK_SMOKE 720/0 haul PASS delivered\n";
        File.WriteAllText(Path.Combine(directory.FullName, "Quicktest-Results.txt"), $"HSK_RESULTS {token}\n" + current);
        Assert.That(Quicktest.FullTestEvidence(run, "Host", token, stale), Is.EqualTo(current));
        Assert.That(Quicktest.FullTestEvidence(run, "Host", token, current + Desynced + "\n"), Does.Contain(Desynced));
    }

    [Test]
    public void RejoinRequestCanResumeOnlyTheCurrentUnstartedLanding()
    {
        const string landing = Multiplayer.Client.HskQuicktestRejoinRequest.LandingDesync;
        string payload = new Multiplayer.Client.HskQuicktestRejoinRequest(-1, landing, Array.Empty<string>()).Encode();

        Assert.That(Multiplayer.Client.HskQuicktestRejoinRequest.TryDecode(payload, -1, out var request), Is.True);
        Assert.That(request.FailedCase, Is.EqualTo(landing));
        Assert.That(Multiplayer.Client.HskQuicktestRejoinRequest.TryDecode(payload, 0, out _), Is.False);
        Assert.That(Multiplayer.Client.HskQuicktestRejoinRequest.TryDecode("-1\n\n", -1, out _), Is.False);
        Assert.That(Multiplayer.Client.HskQuicktestRejoinRequest.TryDecode(payload + "some-test", -1, out _), Is.False);
    }

    [Test]
    public void CommandCoverageKeepsPriorPassesWhenIdsChangeOrScenariosSkip()
    {
        foreach (string role in new[] { "Host", "Client" })
        {
            Directory.CreateDirectory(Path.Combine(run, role));
            foreach (string phase in new[] { "initial", "rejoin" })
            {
                string Coverage(string token) => Path.Combine(run, role, $"HSK-CommandCoverage-{token}-{phase}.tsv");
                string duplicates = "4\t4|Duplicate\tUnverified\n{0}\t5\t5|Duplicate\tUnverified\n";
                File.WriteAllText(Coverage("new"), "header\nabc\t2\t2|A\tUnverified\nabc\t1\t1|B\tRunB\nabc\t3\t3|C\tUnverified\nabc\t" + string.Format(duplicates, "abc"));
                File.WriteAllText(Coverage("old"), "header\ndef\t1\t1|A\tRunA\ndef\t2\t2|B\tUnverified\ndef\t3\t3|C\tUnverified\ndef\t" + string.Format(duplicates, "def"));
                if (role == "Host" || phase == "initial")
                    File.WriteAllText(Coverage("partial"), "header\ndef\t1\t1|A\tUnverified\ndef\t2\t2|B\tUnverified\ndef\t3\t3|C\tRunC\n");
            }
        }
        void WriteReport(string token, string scenario) => File.WriteAllText(Quicktest.ReportPath(run, token),
            $"=== initial ===\nPASS {scenario} same\n=== rejoin ===\nPASS {scenario} same\nPlayer command coverage: 1/3\n");
        WriteReport("old", "RunA");
        WriteReport("partial", "RunC");
        var passes = new Dictionary<string, HashSet<string>> { ["initial"] = new() { "RunB" }, ["rejoin"] = new() { "RunB" } };

        string report = SmokeReport.CoverageSummary(run, "new", "", "", passes);

        Assert.That(report, Does.Contain("1/5 passed on both peers in both phases"));
        Assert.That(report, Does.Contain("Since old: 1 gained this run, 1 not reconfirmed"));
        Assert.That(report, Does.Contain("2/5 ever passed across retained runs; 1 first confirmed this run; 3 never confirmed"));
    }

    [SetUp]
    public void CreateSandbox()
    {
        sandbox = Path.Combine(Path.GetTempPath(), $"Hsk Lab Tests {Guid.NewGuid():N}");
        run = Quicktest.RunPath(sandbox);
        Directory.CreateDirectory(Path.Combine(sandbox, "lab"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Start-HSK-Host+Client.cmd"), Path.Combine(sandbox, "Start-HSK-Host+Client.cmd"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Test-HSK.cmd"), Path.Combine(sandbox, "lab", "Test-HSK.cmd"));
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
    public void StartsBothInstancesBeforeReadinessAndSetsWindowPreferences()
    {
        PrepareProfile();
        var roles = new List<string>();
        using var output = new StringWriter();
        int result = Quicktest.Run(sandbox, new[] { "--no-pause" }, output, game =>
        {
            Assert.That(File.Exists(Path.Combine(run, "Quicktest-Ready.txt")), Is.False);
            roles.Add(game.Role);
            SimulateLaunch(game);
            return null;
        });
        Assert.That(result, Is.Zero, output.ToString());
        Assert.That(roles, Is.EqualTo(new[] { "Host", "Client" }));
        Assert.That(output.ToString(), Does.Contain("Host is ready"));
        foreach (var role in roles)
        {
            var prefs = XElement.Load(Path.Combine(run, role, "Config", "Prefs.xml"));
            Assert.That((string?)prefs.Element("fullscreen"), Is.EqualTo("False"), role);
            Assert.That((string?)prefs.Element("screenWidth"), Is.EqualTo("1120"), role);
            Assert.That((string?)prefs.Element("screenHeight"), Is.EqualTo("768"), role);
        }
        Assert.That((string?)XElement.Load(Path.Combine(run, "Host", "Config", "Prefs.xml")).Element("devMode"), Is.EqualTo("True"));
    }

    [TestCase("PASS", "PASS", "PASS", 0)]
    [TestCase("PASS", "SKIP", "PASS", 2)]
    [TestCase("PASS", "PASS", "FAIL", 1)]
    [TestCase("FAIL", "PASS", "PASS", 1)]
    public void FullQuicktestRunsOfflineChecksAndRequiresBothCompleteGamePhases(
        string offlineResult, string initialResult, string rejoinResult, int expectedCode)
    {
        PrepareProfile();
        using var output = new StringWriter();
        int result = Quicktest.Run(sandbox, new[] { "--test-all", "--no-pause" }, output, game =>
        {
            SimulateLaunch(game);
            var token = Token(game);
            Assert.That(game.Arguments, Does.Contain($"-hsk-lab-test-all={token}"));
            File.AppendAllLines(game.Log, new[]
            {
                "HSK_FULL stale summary FAIL stale-run",
                $"HSK_FULL {token} attempt initial 0 40/3",
                "HSK_SMOKE 40/3 begin RUNNING initial-check",
                $"HSK_SMOKE 40/3 initial-check {initialResult} initial-evidence",
                "HSK_SMOKE 40/3 summary PASS finished",
                $"HSK_FULL {token} attempt rejoin 1 80/3",
                "HSK_SMOKE 80/3 begin RUNNING rejoin-check",
                $"HSK_SMOKE 80/3 rejoin-check {rejoinResult} rejoin-evidence",
                "HSK_SMOKE 80/3 summary PASS finished",
            });
            return null;
        }, (_, path, token) =>
        {
            File.WriteAllText(Quicktest.ReportPath(path, token), $"Offline result: {offlineResult}");
            return 0;
        });
        Assert.That(result, Is.EqualTo(expectedCode), output.ToString());
        var report = File.ReadAllText(Directory.GetFiles(run, "TestAll-*.txt").Single());
        Assert.That(report, Does.Contain($"Offline result: {offlineResult}").And.Contain("initial-check").And.Contain("rejoin-check"));
        foreach (string status in new[] { initialResult, rejoinResult })
            Assert.That(report, Does.Contain($"Phase totals: {(status == "PASS" ? 1 : 0)} passed, " +
                $"{(status == "FAIL" ? 1 : 0)} failed, {(status == "SKIP" ? 1 : 0)} skipped, 0 missing."));
        Assert.That(report, Does.Not.Contain("stale-run"));
        Assert.That(File.ReadAllText(Directory.GetFiles(run, "Quicktest-Done-*.txt").Single()),
            Is.EqualTo(expectedCode == 0 ? "PASS" : expectedCode == 1 ? "FAIL" : "INCOMPLETE"));
    }

    [Test]
    public void PassHistorySurvivesVersionsAndOnlyARefreshCanRemoveAnEarlierPass()
    {
        PrepareProfile();
        void Record(string token, string mode, int age, string initial, string rejoin, string summary = "Overall result: FAIL")
        {
            string report = Quicktest.ReportPath(run, token);
            File.WriteAllText(report, $"Quicktest profile fingerprint: build-{age}\n{mode}\n=== initial ===\n{initial}\n=== rejoin ===\n{rejoin}\n{summary}\n");
            File.SetLastWriteTimeUtc(report, DateTime.UtcNow.AddMinutes(-age));
        }
        const string earlier = "PASS kept-on-reuse evidence\nPASS invalidated evidence\nPASS skip-keeps-pass evidence";
        Record("old", "", 6, earlier, earlier);
        Record("reuse", "No matching paired passes to reuse. Running the full in-game suite.", 5,
            "FAIL kept-on-reuse evidence\nPASS new-paired evidence", "PASS new-paired evidence");
        Record("refresh", "Quicktest pass history: refresh", 4,
            "FAIL invalidated evidence\nPASS initial-only evidence\nSKIP skip-keeps-pass",
            "PASS invalidated evidence\nPENDING initial-only\nPASS rejoin-only evidence\nSKIP skip-keeps-pass");
        Record("reuse-again", "Quicktest pass history: reuse", 3,
            "REUSED new-paired", "REUSED new-paired");
        Record("unfinished", "", 2, "PASS incomplete evidence", "PASS incomplete evidence", "");
        Record("current", "", 1, "PASS self evidence", "PASS self evidence");

        Assert.That(QuicktestPassedCases.PreviouslyPassed(run, "current"),
            Is.EqualTo(new[] { "kept-on-reuse", "new-paired", "skip-keeps-pass" }));
        Record("restored", "Quicktest pass history: refresh", 0, "PASS invalidated evidence", "PASS invalidated evidence");
        Assert.That(QuicktestPassedCases.PreviouslyPassed(run, "current"),
            Is.EqualTo(new[] { "invalidated", "kept-on-reuse", "new-paired", "skip-keeps-pass" }));
    }

    [Test]
    public void FullQuicktestPreparesATokenScopedPassPlanOnlyWhenRequested()
    {
        PrepareProfile();
        File.WriteAllText(Path.Combine(run, "manifest.json"),
            $"{{\"patches\":[\"0007-wire-parallel-quicktest.patch\"],\"file\":\"{Multiplayer.Client.HskQuicktestPassPlan.SourcePath}\"}}");
        const string reusable = "mp-bill-paused";
        const string phaseResult = "PASS " + reusable + " evidence";
        File.WriteAllText(Quicktest.ReportPath(run, "previous"),
            $"Quicktest profile fingerprint: previous-version\n=== initial ===\n{phaseResult}\n=== rejoin ===\n{phaseResult}\nOverall result: PASS\n");

        foreach (bool skipPassed in new[] { false, true })
        {
            var options = new[] { "--test-all", "--no-pause" }.Concat(skipPassed ? new[] { "--skip-passed" } : Array.Empty<string>()).ToArray();
            using var output = new StringWriter();
            int status = Quicktest.Run(sandbox, options, output, game =>
            {
                var token = Token(game);
                var plan = Path.Combine(run, Multiplayer.Client.HskQuicktestPassPlan.FileName);
                Assert.That(File.ReadAllText(Quicktest.ReportPath(run, token)),
                    Does.Contain(skipPassed ? "Quicktest pass history: reuse" : "Quicktest pass history: refresh"));
                Assert.That(File.Exists(plan), Is.EqualTo(skipPassed));
                Assert.That(game.Arguments.Contains($"-hsk-lab-skip-passed={token}"), Is.EqualTo(skipPassed && game.Role == "Host"));
                if (skipPassed)
                {
                    var lines = File.ReadAllLines(plan);
                    Assert.That(Multiplayer.Client.HskQuicktestPassPlan.Read(token, lines), Is.EqualTo(new[] { reusable }));
                    Assert.That(Multiplayer.Client.HskQuicktestPassPlan.Read("another-launch", lines), Is.Empty);
                }
                SimulateLaunch(game);
                File.AppendAllText(game.Log, $"HSK_FULL {token} summary INCOMPLETE fake-landing\n");
                return null;
            }, (_, path, token) =>
            {
                File.WriteAllText(Quicktest.ReportPath(path, token), "Offline result: PASS\n");
                return 0;
            });
            Assert.That(status, Is.EqualTo(2), output.ToString());
        }
    }

    [Test]
    public void SkipPassedRequiresTheFullSuiteAndACompatibleDeployedBuild()
    {
        PrepareProfile();
        Assert.Throws<ArgumentException>(() => Quicktest.Run(sandbox, new[] { "--skip-passed" }));
        Assert.That(Assert.Throws<InvalidOperationException>(() => Quicktest.Run(sandbox,
            new[] { "--test-all", "--skip-passed" }))!.Message, Does.Contain("Deploy"));
        Assert.That(Directory.GetFiles(run, "TestAll-*.txt"), Is.Empty);
    }

    [Test]
    public void HistoricalPassPlanKeepsSetupAndDependentScenarios()
    {
        string[] independent = { "mp-bill-paused", "ce-melee-equipment", "ce-melee-impact" };
        var candidates = independent.Append("unreviewed-case").Append("mp-session-cleanup");

        Assert.That(Multiplayer.Client.HskQuicktestResumePlan.Reusable(candidates, independent, Array.Empty<string>()),
            Is.EqualTo(new[] { "mp-bill-paused" }));
    }

    [Test]
    public void BroadReuseSkipsPairedCommandsButRunsLiveSetupAndIncompleteSharedFixtures()
    {
        string[] catalog = { "mp-facility-door-hold-open", "mp-pawn-medical-care", "mp-caravan-split",
            "mp-settle-existing-map", "mp-session-cleanup", "inventory-haul-command", "stargate-checkpoint-transfer" };
        var history = catalog.Except(new[] { "mp-settle-existing-map" }).Append("removed-command");
        var reused = Multiplayer.Client.HskQuicktestResumePlan.ReusableCommands(history, catalog, Array.Empty<string>());
        Assert.That(reused, Is.EqualTo(new[] { "mp-facility-door-hold-open", "mp-pawn-medical-care" }));
        Assert.That(Multiplayer.Client.HskQuicktestResumePlan.ReusableCommands(reused, catalog, Array.Empty<string>()), Is.EqualTo(reused));
        var complete = Multiplayer.Client.HskQuicktestResumePlan.ReusableCommands(catalog, catalog, Array.Empty<string>());
        Assert.That(complete, Does.Contain("mp-caravan-split").And.Contain("mp-settle-existing-map"));
    }

    [TestCase("policy", "RimWorld.Policy", "set_RenamableLabel", "RimWorld.Policy.set_RenamableLabel")]
    [TestCase("mp-crate-eject", "RimWorld.Building_Casket", "EjectContents", "RimWorld.Building_Crate.EjectContents")]
    public void PassedScenarioWithAnUnconfirmedCommandRunsUntilBothInventoriesAgreeInBothPhases(
        string scenario, string type, string method, string replay)
    {
        const string token = "70-80-90";
        string result = $"PASS {scenario} thing=1|{replay}@9/p0:True\nPASS other ok\n";
        Directory.CreateDirectory(run);
        File.WriteAllText(Quicktest.ReportPath(run, token), $"=== initial ===\n{result}=== rejoin ===\n{result}Player command coverage: test\nOverall result: PASS\n");
        string signature = $"7|SyncMethod|0|0|False|False|{type}, Assembly-CSharp::{method}<>(String):Void";
        string FileFor(string role, string phase) => Path.Combine(run, role, $"HSK-CommandCoverage-{token}-{phase}.tsv");
        foreach (var role in new[] { "Host", "Client" })
        {
            Directory.CreateDirectory(Path.Combine(run, role));
            foreach (var phase in new[] { "initial", "rejoin" })
                File.WriteAllText(FileFor(role, phase), $"Header\nfp\t7\t{signature}\t{scenario}\n");
        }
        var client = FileFor("Client", "rejoin");
        File.WriteAllText(client, $"Header\nfp\t7\t{signature}\tUnverified\n");
        Assert.That(QuicktestPassedCases.PreviouslyPassed(run, "next"), Is.EqualTo(new[] { "other" }));
        File.Copy(FileFor("Host", "rejoin"), client, true);
        Assert.That(QuicktestPassedCases.PreviouslyPassed(run, "next"), Is.EquivalentTo(new[] { "other", scenario }));
    }

    [Test]
    public void ReuseRequiresEveryMemberOfAnIsolatedFamilyAndIsStableOnTheReceivingPeer()
    {
        string[] scopes = { "mp-letter-joiner-accept", "mp-letter-joiner-reject", "mp-letter-ransom-accept", "mp-letter-ransom-reject" };
        var candidates = scopes.Take(3).Append("mp-bill-paused").Append("mp-session-cleanup").ToArray();
        string[] independent = { "mp-bill-paused", "mp-letter-ransom-accept" };
        var expected = new[] { "mp-bill-paused", "mp-letter-joiner-accept", "mp-letter-joiner-reject" };
        var actual = Multiplayer.Client.HskQuicktestResumePlan.Reusable(candidates, independent, scopes);
        Assert.That(actual, Is.EqualTo(expected));
        Assert.That(Multiplayer.Client.HskQuicktestResumePlan.Reusable(actual, independent, scopes), Is.EqualTo(expected));
        Assert.That(Multiplayer.Client.HskQuicktestResumePlan.Reusable(candidates, independent, scopes.Skip(1)), Is.EqualTo(new[] { "mp-bill-paused" }));
    }

    [Test]
    public void RejoinRebuildsTransitiveSetupsAndLeavesOtherChainsIndependent()
    {
        const string equipment = "ce-melee-equipment";
        const string attack = "ce-melee-attack-order";
        const string impact = "ce-melee-impact";
        const string rifle = "ce-rifle-unload-reload";
        var retained = new HashSet<string> { equipment, attack, "ce-melee-targeting", rifle, "ce-rifle-magazine-refilled" };
        var failed = new HashSet<string>();

        Assert.That(Multiplayer.Client.HskQuicktestResumePlan.RunCommand(equipment, retained, failed), Is.True);
        Assert.That(Multiplayer.Client.HskQuicktestResumePlan.RunCommand(attack, retained, failed), Is.True);
        Assert.That(Multiplayer.Client.HskQuicktestResumePlan.RunCommand(rifle, retained, failed), Is.False);

        failed.Add(equipment);
        Assert.That(Multiplayer.Client.HskQuicktestResumePlan.FailedSetup(impact, failed), Is.EqualTo(equipment));
        Assert.That(Multiplayer.Client.HskQuicktestResumePlan.FailedSetup("ce-rifle-magazine-refilled", failed), Is.Null);
        Assert.That(Multiplayer.Client.HskQuicktestResumePlan.RunCommand(equipment, retained, failed), Is.False);
    }

    [Test]
    public void LaborerCleanupDeduplicatesQuestPartsAndKeepsExistingPawns()
    {
        var workers = Multiplayer.Client.HskFixtureCleanup.NewQuestPawns(new[] { 19, 25, 22, 25, 4 }, id => id, 22);
        Assert.That(workers, Is.EqualTo(new[] { 22, 25 }));
    }

    [TestCase(true, false, false, false)]
    [TestCase(false, true, false, false)]
    [TestCase(false, false, true, false)]
    [TestCase(false, false, false, true)]
    public void OnlyScheduledPortalTestsCreateAnIncidentSource(bool reuse, bool retain, bool failed, bool expected)
    {
        const string portal = "mp-map-portal-loading";
        HashSet<string> WithPortal(bool include) => include ? new() { portal } : new();
        Assert.That(Multiplayer.Client.HskQuicktestResumePlan.Scheduled(portal,
            WithPortal(reuse), WithPortal(retain), WithPortal(failed)), Is.EqualTo(expected));
    }

    [Test]
    public void RetiringTheCorpseCopyPreservesTheOriginalPawnsWorkAndTechRecords()
    {
        object original = new(), copy = new();
        var tables = new[] { new System.Collections.Hashtable(), new System.Collections.Hashtable() };
        foreach (var table in tables) { table.Add(original, 1); table.Add(copy, 2); }
        Multiplayer.Client.HskFixtureCleanup.ForgetPawn(tables, copy);
        Multiplayer.Client.HskFixtureCleanup.ForgetPawn(tables, copy);
        foreach (var table in tables)
            Assert.That(table.Keys, Is.EquivalentTo(new[] { original }));
    }

    [Test]
    public void QuicktestGunsDeclareMassAndSmeltingBehavior()
    {
        var guns = Directory.GetFiles(Path.Combine(TestContext.CurrentContext.TestDirectory, "Defs"), "*.xml")
            .SelectMany(path => XDocument.Load(path).Root!.Elements("ThingDef"))
            .Where(def => (string?)def.Attribute("ParentName") == "BaseGun").ToArray();
        Assert.That(guns.Select(gun => (string?)gun.Element("defName")), Does.Contain("HSK_QuicktestCiwsGun").And.Contain("HSK_QuicktestWeaponPlatform"));
        foreach (var gun in guns)
        {
            Assert.That((decimal?)gun.Element("statBases")?.Element("Mass"), Is.GreaterThan(0m));
            Assert.That((bool?)gun.Element("smeltable") == false || gun.Element("costList")?.HasElements == true, Is.True);
        }
    }

    [Test]
    public void RejoinCleanupHandlesMissingHoldersAndRetiresOnlyTrackedPassengersOnce()
    {
        var holders = new[] { "nested", "no-container", "other" };
        var found = Multiplayer.Client.HskFixtureCleanup.TrackedPassengers(holders, holder => holder switch
        {
            "nested" => new[] { 41, 10, 7 },
            "other" => new[] { 41, 99 },
            _ => null!,
        }, id => id, new HashSet<int> { 10, 41, 100 });

        Assert.That(found, Is.EqualTo(new[] { 10, 41 }));
    }

    [Test]
    public void IncludesTheHostInspectorRegressionInTheFullResult()
    {
        PrepareProfile();
        const string token = "10-20-30";
        File.WriteAllText(Quicktest.ReportPath(run, token), "Offline result: PASS\n");
        static string Phase(string phase, int attempt, int tick) => $"HSK_FULL {token} attempt {phase} {attempt} {tick}/3\n" +
            $"HSK_SMOKE {tick}/3 begin RUNNING after-ticks\nHSK_SMOKE {tick}/3 after-ticks PASS same\n" +
            $"HSK_SMOKE {tick}/3 summary PASS passed=1,failed=0,skipped=0\n";
        string log = Phase("initial", 0, 40) + Phase("rejoin", 1, 80);
        using var output = new StringWriter();

        Assert.That(SmokeReport.CompleteFull(run, token, log + "HSK_UI_CHECK stale FAIL old\n", log, output), Is.Zero);
        Assert.That(SmokeReport.CompleteFull(run, token, log + $"HSK_UI_CHECK {token} FAIL missing-bio\n", log, output), Is.EqualTo(1));
        Assert.That(output.ToString(), Does.Contain("FAIL missing-bio").And.Not.Contain("FAIL old"));
    }

    [Test]
    public void ReportsEvidenceWithSpacesAndComparesItInBothPhases()
    {
        PrepareProfile();
        const string token = "10-20-30";
        File.WriteAllText(Quicktest.ReportPath(run, token), "Offline result: PASS\n");
        const string details = "blueprint=(85, 0, 81)|label=HSK Test Fridge";
        string Phase(string name, int attempt, int tick) => $"HSK_FULL {token} attempt {name} {attempt} {tick}/3\n" +
            $"HSK_SMOKE {tick}/3 begin RUNNING fixture\nHSK_SMOKE {tick}/3 fixture PASS {details}\n" +
            $"HSK_SMOKE {tick}/3 summary PASS passed=1,failed=0,skipped=0\n";
        string log = Phase("initial", 0, 40) + Phase("rejoin", 1, 80);
        using var output = new StringWriter();

        Assert.That(SmokeReport.CompleteFull(run, token, log, log, output), Is.Zero);
        Assert.That(output.ToString(), Does.Contain($"PASS fixture {details}").And.Not.Contain("PENDING fixture"));
        Assert.That(SmokeReport.CompleteFull(run, token, log, log.Replace("HSK Test Fridge", "Other Fridge"), output), Is.EqualTo(1));
    }

    [Test]
    public void PassingRejoinSummariesCannotMakeAnInitialFailureAnOverallPass()
    {
        PrepareProfile();
        const string token = "10-20-30";
        File.WriteAllText(Quicktest.ReportPath(run, token), "Offline result: PASS\n");
        string log = $"HSK_FULL {token} attempt initial 0 40/3\nHSK_SMOKE 40/3 begin RUNNING haul\n" +
            "HSK_SMOKE 40/3 haul FAIL wrong-destination\nHSK_SMOKE 40/3 summary FAIL passed=0,failed=1,skipped=0\n" +
            $"HSK_FULL {token} attempt rejoin 1 80/3\nHSK_SMOKE 80/3 begin RUNNING haul\n" +
            "HSK_SMOKE 80/3 haul PASS delivered\nHSK_SMOKE 80/3 summary PASS passed=1,failed=0,skipped=0\n";
        using var output = new StringWriter();

        Assert.That(SmokeReport.CompleteFull(run, token, log, log, output), Is.EqualTo(1));
        Assert.That(output.ToString(), Does.Contain("Host completion PASS").And.Contain("Overall result: FAIL"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PerformanceFishSettingsDisableTheWholeListerFamilyAndKeepOtherOptions(bool exists)
    {
        string path = Path.Combine(sandbox, HskProfileCompatibility.FishSettingsFile);
        if (exists)
            File.WriteAllText(path, "<SettingsBlock><ModSettings Class='PerformanceFish.FishSettings'><Version>0.6.1.0</Version>" +
                "<Listers.ThingsPrepatches.RemovePatch/><RoomOptimizations.Role_Patch><enabled>True</enabled>" +
                "</RoomOptimizations.Role_Patch></ModSettings></SettingsBlock>");

        HskProfileCompatibility.ConfigureFishLister(path, new Version(0, 6, 2, 0));

        var settings = XDocument.Load(path).Root!.Element("ModSettings")!;
        string[] patches = { "AddPatch", "RemovePatch", "ContainsPatch", "ClearPatch", "GetThingsOfTypePatch", "GetThingsOfTypeIntoListPatch" };
        Assert.That((string?)settings.Element("Version"), Is.EqualTo("0.6.2.0"));
        Assert.That(patches.Select(patch => (string?)settings.Element("Listers.ThingsPrepatches." + patch)?.Element("enabled")),
            Is.All.EqualTo("False"));
        if (exists)
            Assert.That((string?)settings.Element("RoomOptimizations.Role_Patch")?.Element("enabled"), Is.EqualTo("True"));
        string first = File.ReadAllText(path);
        HskProfileCompatibility.ConfigureFishLister(path, new Version(0, 6, 2, 0));
        Assert.That(File.ReadAllText(path), Is.EqualTo(first));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void OptimizerConfigurationDisablesUnapprovedOptionsAndPreservesApprovedPreferences(bool exists)
    {
        const string plant = "PerformanceOptimizer.Optimization_Plant_TickLong";
        const string ui = "PerformanceOptimizer.Optimization_MainButtonsRoot_DoButtons";
        const string colors = "PerformanceOptimizer.Optimization_PlantFallColors_GetFallColorFactor";
        const string wind = "PerformanceOptimizer.Optimization_WindManager_WindManagerTick";
        const string speed = "PerformanceOptimizer.Optimization_DoPlaySettings_DoTimespeedControls";
        const string external = "External.NewOptimization";
        var inventory = new PerformanceOptimizerCompatibility.Inventory(
            Multiplayer.Client.Patches.HskPerformanceOptimizerPolicy.ReviewedSha256, new[] { plant, ui, colors, wind, speed });
        string path = Path.Combine(sandbox, PerformanceOptimizerCompatibility.SettingsFile);
        File.WriteAllText(Path.Combine(sandbox, "ModsConfig.xml"), "<ModsConfigData><activeMods>" +
            "<li>rwmt.multiplayer</li><li>taranchuk.performanceoptimizer</li></activeMods></ModsConfigData>");
        if (exists)
            File.WriteAllText(path, "<SettingsBlock><ModSettings Class='PerformanceOptimizer.PerformanceOptimizerSettings'>" +
                $"<optimizations><li Class='{plant}'/><li Class='{plant}'><enabled>True</enabled><refreshRate>5600</refreshRate></li>" +
                $"<li Class='{colors}'><enabled>False</enabled></li><li Class='{speed}'><enabled>False</enabled>" +
                $"<disableSpeedButtons>True</disableSpeedButtons></li><li Class='{external}'/></optimizations></ModSettings></SettingsBlock>");

        HskProfileCompatibility.Apply(sandbox, sandbox, "Solo");
        Assert.That(File.Exists(path), Is.EqualTo(exists));
        PerformanceOptimizerCompatibility.Configure(path, inventory);
        var root = XDocument.Load(path).Root;
        var entries = root!.Descendants("optimizations").Elements("li").ToLookup(entry => (string?)entry.Attribute("Class"));
        Assert.That(entries[plant].Select(entry => (string?)entry.Element("enabled")), Is.Not.Empty.And.All.EqualTo("False"));
        Assert.That(entries[ui].Single().Element("enabled")!.Value, Is.EqualTo("False"));
        Assert.That(entries[wind], Is.Empty);
        Assert.That(PerformanceOptimizerCompatibility.UnsafeSettings(root, inventory), Is.Empty);
        if (exists)
        {
            Assert.That((string?)entries[plant].Last().Element("refreshRate"), Is.EqualTo("5600"));
            Assert.That((string?)entries[colors].Single().Element("enabled"), Is.EqualTo("False"));
            Assert.That((string?)entries[speed].Single().Element("disableSpeedButtons"), Is.EqualTo("False"));
            Assert.That((string?)entries[external].Single().Element("enabled"), Is.EqualTo("False"));
            string report = Path.Combine(sandbox, "optimizer-audit.tsv");
            PerformanceOptimizerCompatibility.WriteReport(report, inventory, root, root);
            Assert.That(File.ReadAllText(report), Does.Contain($"{external}\tBlock\tDisabled\tDisabled\tSettings only"));
        }

        string updated = File.ReadAllText(path);
        PerformanceOptimizerCompatibility.Configure(path, inventory);
        Assert.That(File.ReadAllText(path), Is.EqualTo(updated));
    }

    [TestCase(0, 6, 2)]
    [TestCase(2, 6, 1)]
    [TestCase(6, 4, 0)]
    public void FixturePsycastsReachTheRequiredLevelWithNativeImplantSemantics(int level, int required, int calls)
    {
        int initial = level;
        int changes = 0;
        Multiplayer.Client.HskPsycastFixture.EnsureLevel(required, () => level, delta =>
        {
            level = level == 0 ? 1 : level + delta;
            changes++;
        });
        Assert.That(level, Is.EqualTo(Math.Max(initial, required)));
        Assert.That(changes, Is.EqualTo(calls));
    }

    [Test]
    public void NativeControlsAreLastInTheFullProfileAndRemovableWithoutChangingOtherPackages()
    {
        PrepareProfile();
        var data = Path.Combine(run, "Host");
        var file = Path.Combine(data, "Config", "ModsConfig.xml");
        File.WriteAllText(file, "<ModsConfigData><activeMods><li>ludeon.rimworld</li><li>rwmt.multiplayer</li></activeMods></ModsConfigData>");
        QuicktestNativeControls.SetActive(data, true);
        QuicktestNativeControls.SetActive(data, true);
        string[] Packages() => XElement.Load(file).Element("activeMods")!.Elements("li").Select(x => x.Value).ToArray();
        Assert.That(Packages(), Is.EqualTo(new[] { "ludeon.rimworld", "rwmt.multiplayer", QuicktestNativeControls.Package }));
        QuicktestNativeControls.SetActive(data, false);
        Assert.That(Packages(), Is.EqualTo(new[] { "ludeon.rimworld", "rwmt.multiplayer" }));
    }

    [TestCase(true, true, "caster")]
    [TestCase(false, true, "recipient")]
    [TestCase(false, false, null)]
    public void PsycastTargetsRequireNativeAcceptance(bool self, bool nearby, string? expected)
    {
        Assert.That(Multiplayer.Client.HskPsycastFixture.SelectTarget("caster", "recipient",
            pawn => pawn == "caster" ? self : nearby), Is.EqualTo(expected));
    }

    [TestCase(true, false, true, false)]
    [TestCase(true, false, false, true)]
    [TestCase(true, true, true, true)]
    [TestCase(false, false, true, false)]
    public void OrderFixtureOnlyRelaxesAnActiveHeatLimitForABlockedCast(bool current, bool canCast, bool overflow, bool expected) =>
        Assert.That(Multiplayer.Client.HskPsycastFixture.HeatLimitForOrder(current, canCast, overflow), Is.EqualTo(expected));

    [Test]
    public void InstalledCoreControlsKeepTheirNativeReceiversAndResolveTheirFixtureReferences()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "lab", "tools", "HskLab", "HskLab.Cli.csproj")))
            directory = directory.Parent;
        string defs = Path.Combine(directory?.FullName ?? TestContext.CurrentContext.TestDirectory, ".lab", "r", "HSK-quicktest", "game", "Data", "Core", "Defs");
        if (!Directory.Exists(defs)) Assert.Ignore("Requires the pinned RimWorld Core XML installed in Quicktest.");
        var value = QuicktestNativeControls.Definitions(
            XElement.Load(Path.Combine(defs, "ThingDefs_Buildings", "Buildings_Security_Turrets.xml")),
            XElement.Load(Path.Combine(defs, "ThingDefs_Items", "Items_Resource_Shell.xml")),
            XElement.Load(Path.Combine(defs, "ThingDefs_Buildings", "Buildings_Furniture.xml"))).Descendants("value").Single();
        const string prefix = QuicktestNativeControls.Prefix;
        XElement Def(string name) => value.Elements().Single(d => (string?)d.Element("defName") == prefix + name);
        Assert.That((string?)Def("Turret_Mortar").Element("building")?.Element("turretGunDef"), Is.EqualTo(prefix + "Artillery_Mortar"));
        Assert.That((string?)Def("Turret_RocketswarmLauncher").Element("thingClass"), Is.EqualTo("Building_TurretRocket"));
        Assert.That((string?)Def("Gun_RocketswarmLauncher").Descendants("defaultProjectile").Single(), Is.EqualTo(prefix + "Proj_Rocket"));
        Assert.That((string?)Def("Shell_HighExplosive").Element("projectileWhenLoaded"), Is.EqualTo(prefix + "Bullet_Shell_HighExplosive"));
        Assert.That((string?)Def("SunLamp").Element("thingClass"), Is.EqualTo("Building_SunLamp"));
        var roleDef = Def("Role");
        Assert.That((string?)roleDef.Element("preceptClass"), Is.EqualTo("Precept_RoleMulti"));
        Assert.That((int?)roleDef.Element("activationBelieverCount"), Is.Zero);
        Assert.That((int?)roleDef.Element("deactivationBelieverCount"), Is.EqualTo(-1));
        Assert.That((string?)roleDef.Element("roleRequirements")?.Attribute("Inherit"), Is.EqualTo("False"));
        Assert.That((string?)roleDef.Descendants("li").Single().Attribute("Class"), Is.EqualTo("RoleRequirement_SameIdeo"));
        Assert.That(value.Elements().All(d => d.Element("designationCategory") == null), Is.True);
        var keys = value.Elements().Select(def => (string?)def.Element("defName") ?? (string?)def.Attribute("Name")).ToHashSet();
        Assert.That(value.Descendants().Where(node => !node.HasElements && node.Value.StartsWith(prefix, StringComparison.Ordinal))
            .All(node => keys.Contains(node.Value)), Is.True);
        Assert.That(value.Elements().Attributes("ParentName").Where(parent => parent.Value.StartsWith(prefix, StringComparison.Ordinal))
            .All(parent => keys.Contains(parent.Value)), Is.True);
        PrepareProfile();
        foreach (var role in new[] { "Host", "Client" })
            File.WriteAllText(Path.Combine(run, role, "Config", "ModsConfig.xml"), "<ModsConfigData><activeMods><li>ludeon.rimworld</li></activeMods></ModsConfigData>");
        foreach (string relative in new[] { "ThingDefs_Buildings/Buildings_Security_Turrets.xml", "ThingDefs_Items/Items_Resource_Shell.xml",
                     "ThingDefs_Buildings/Buildings_Furniture.xml" })
        {
            string dest = Path.Combine(run, "game", "Data", "Core", "Defs", relative);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(Path.Combine(defs, relative), dest);
        }
        QuicktestNativeControls.Install(run);
        foreach (var role in new[] { "Host", "Client" })
            Assert.That(File.ReadAllText(Path.Combine(run, role, "Config", "ModsConfig.xml")), Does.Contain(QuicktestNativeControls.Package));
        Assert.That(XElement.Load(Path.Combine(run, "game", "Mods", "HSKLabNativeControls", "Patches", "NativeControls.xml"))
            .Descendants("ThingDef").Count(), Is.EqualTo(14));
    }

    [Test]
    public void ExtractorDonorsUseAnEligibleStandaloneGeneOnlyWhenNeeded()
    {
        string[] candidates = { "ordinary", "inherited", "both" };
        string? Supplement(params string[] existing) => Multiplayer.Client.HskGeneDonor.Supplement(existing, candidates,
            gene => gene is "inherited" or "both", gene => gene is "ordinary" or "both");
        Assert.That(Supplement(), Is.EqualTo("both"));
        Assert.That(Supplement("inherited"), Is.EqualTo("both"));
        Assert.That(Supplement("ordinary"), Is.EqualTo("both"));
        Assert.That(Supplement("ordinary", "inherited"), Is.Null);
        Assert.That(Supplement("both"), Is.Null);
    }

    [Test]
    public void APhaseRetryKeepsPairedLiveEvidenceAndRebuildsEveryLinkOfAnIncompleteChain()
    {
        string[] wreck = { "wreck-salvage-designation", "wreck-salvage-command", "wreck-food-loot" };
        string[] turret = { "ce-assign-command", "ce-turret-burst", "ce-turret-reload" };
        var commands = new[] { wreck[0], wreck[1], turret[0] };
        string[] Keep(IEnumerable<string> history, bool retry) => Multiplayer.Client.HskQuicktestResumePlan.ReusableCommands(
            history, commands, Array.Empty<string>(), samePhase: retry);
        Assert.That(Keep(wreck.Concat(turret.Take(2)), true), Is.EquivalentTo(wreck));
        foreach (var missing in wreck)
            Assert.That(Keep(wreck.Except(new[] { missing }).Concat(turret), true), Is.EquivalentTo(turret));
        Assert.That(Keep(wreck.Concat(turret), false), Is.Empty);
    }

    [Test]
    public void PairedCheckpointActionsRunOncePerPhaseEvenWhenUnrelatedCasesNeedRetries()
    {
        const string gate = "stargate-checkpoint-transfer";
        string[] catalog = { gate, "mp-research-project-selection" };
        var (pending, paired) = Multiplayer.Client.HskQuicktestResumePlan.Review(
            (new[] { gate }, new[] { catalog[1] }), (new[] { gate }, new[] { catalog[1] }));
        Assert.That(pending, Is.EqualTo(new[] { catalog[1] }));
        string[] Keep(string[] passed, bool samePhase) => Multiplayer.Client.HskQuicktestResumePlan.ReusableCommands(
            passed, catalog, Array.Empty<string>(), samePhase);
        Assert.That(Keep(paired, true), Is.EqualTo(new[] { gate }));
        Assert.That(Keep(paired, false), Is.Empty);
        Assert.That(Keep(Array.Empty<string>(), true), Is.Empty);
    }

    [Test]
    public void AnUnfinishedCaseOnEitherPeerRemainsEligibleForRetry()
    {
        string[] hostSkips = Enumerable.Range(1, 26).Select(i => $"missing-{i}").ToArray();
        var (pending, paired) = Multiplayer.Client.HskQuicktestResumePlan.Review(
            (new[] { "done", "host-only" }, hostSkips),
            (new[] { "done", "missing-2" }, new[] { "host-only", "missing-1" }));
        Assert.That(pending, Is.EquivalentTo(hostSkips.Append("host-only")));
        Assert.That(paired, Is.EqualTo(new[] { "done" }));
    }

    [Test]
    public void LauncherWaitsForBothPeerReviewsAndUsesTheRetriedOutcome()
    {
        PrepareProfile();
        const string token = "10-20-30";
        File.WriteAllText(Quicktest.ReportPath(run, token), "Offline result: PASS\n");
        string Attempt(string phase, int number, int tick, bool blocked) =>
            $"HSK_FULL {token} attempt {phase} {number} {tick}/3\nHSK_FULL {token} review-required {phase} {number}\n" +
            $"HSK_SMOKE {tick}/3 begin RUNNING fixture\nHSK_SMOKE {tick}/3 fixture " + (blocked ? "SKIP no-item" : "PASS replayed") +
            $"\nHSK_SMOKE {tick}/3 summary " + (blocked ? "INCOMPLETE passed=0,failed=0,skipped=1" : "PASS passed=1,failed=0,skipped=0") + "\n";
        string log = Attempt("initial", 0, 40, false) + $"HSK_FULL {token} phase-reviewed initial 0 outstanding=0\n" +
            Attempt("rejoin", 1, 80, true);
        using var output = new StringWriter();
        Assert.That(SmokeReport.CompleteFull(run, token, log, log, output), Is.Null);
        log += $"HSK_FULL {token} retry rejoin 1 count=1 cases=fixture\n";
        string blocked = log + Attempt("rejoin", 2, 120, true) + $"HSK_FULL {token} phase-reviewed rejoin 2 outstanding=1\n";
        using var blockedReport = new StringWriter();
        Assert.That(SmokeReport.CompleteFull(run, token, blocked, blocked, blockedReport), Is.EqualTo(2));
        Assert.That(blockedReport.ToString(), Does.Contain("BLOCKED fixture no-item").And.Contain("1 blocked after retry"));
        log += Attempt("rejoin", 2, 120, false);
        string reviewed = log + $"HSK_FULL {token} phase-reviewed rejoin 2 outstanding=0\n";
        Assert.That(SmokeReport.CompleteFull(run, token, reviewed, log, output), Is.Null);
        Assert.That(SmokeReport.CompleteFull(run, token, reviewed, reviewed, output), Is.Zero);
        Assert.That(output.ToString(), Does.Contain("PASS fixture replayed").And.Not.Contain("SKIP fixture"));
    }

    [Test]
    public void FullReportWaitsForTheSameCompletedRejoinAttemptAndPreservesLateDesyncs()
    {
        PrepareProfile();
        const string token = "10-20-30";
        string report = Quicktest.ReportPath(run, token);
        File.WriteAllText(report, "Offline result: PASS\n");
        static string Attempt(string phase, int number, int tick) => string.Join("\n", new[]
        {
            $"HSK_FULL {token} attempt {phase} {number} {tick}/3",
            $"HSK_SMOKE {tick}/3 begin RUNNING after-ticks",
            $"HSK_SMOKE {tick}/3 after-ticks PASS same",
            $"HSK_SMOKE {tick}/3 summary PASS passed=1,failed=0,skipped=0",
            "",
        });
        string initial = Attempt("initial", 0, 40);
        string firstRejoin = initial + Attempt("rejoin", 1, 80);
        string recovering = firstRejoin + $"HSK_FULL {token} desync rejoin 1 after-ticks\n";
        string finalAttempt = Attempt("rejoin", 2, 120);
        using var output = new StringWriter();

        Assert.That(SmokeReport.CompleteFull(run, token, firstRejoin, initial, output), Is.Null);
        Assert.That(SmokeReport.CompleteFull(run, token, firstRejoin, recovering, output), Is.Null);
        Assert.That(SmokeReport.CompleteFull(run, token, firstRejoin, recovering + finalAttempt, output), Is.Null);
        Assert.That(File.ReadAllText(report), Is.EqualTo("Offline result: PASS\n"));
        Assert.That(SmokeReport.CompleteFull(run, token, firstRejoin + finalAttempt, recovering + finalAttempt, output), Is.EqualTo(1));
        Assert.That(output.ToString(), Does.Contain("rejoin-attempt=2@120/3").And.Contain("desync rejoin 1 after-ticks"));
    }

    [Test]
    public void RecoveredReportKeepsTheDesyncAndComparesOnlyPairedAttempts()
    {
        PrepareProfile();
        const string token = "10-20-30";
        File.WriteAllText(Quicktest.ReportPath(run, token), "Offline result: PASS\n");
        string Log(bool host) => string.Join("\n", new[]
        {
            $"HSK_FULL {token} attempt initial 0 40/3",
            $"HSK_FULL {token} fixture-context initial 0 seed=seed-one tile=17 map-tick=2 map-rng=01",
            $"HSK_FULL {token} fixture-injury initial 0 tick=45 role=counselor pawn=7 damage=Burn",
            "HSK_SMOKE 40/3 begin RUNNING first,broken,last",
            "HSK_SMOKE 40/3 first PASS paired",
            host ? "HSK_SMOKE 40/3 last PASS host-ran-ahead" : "HSK_SMOKE 40/3 broken FAIL multiplayer-desynced",
            host ? $"HSK_FULL {token} world-ready initial 0" : $"HSK_FULL {token} rejoin-stage initial 0 ClientPlaying simulating=False hasGame=True",
            $"HSK_FULL {token} attempt initial 1 80/3",
            "HSK_SMOKE 80/3 begin RUNNING last",
            "HSK_SMOKE 80/3 last PASS after-reconnect",
            $"HSK_FULL {token} attempt rejoin 2 120/3",
            "HSK_SMOKE 120/3 begin RUNNING rejoin-check",
            "HSK_SMOKE 120/3 rejoin-check PASS checkpoint",
            $"HSK_FULL {token} summary FAIL completed",
        });
        using var output = new StringWriter();
        Assert.That(SmokeReport.CompleteFull(run, token, Log(true), Log(false), output), Is.EqualTo(1));
        Assert.That(output.ToString(), Does.Contain("FAIL broken").And.Contain("PASS last after-reconnect")
            .And.Contain("world-ready initial 0").And.Contain("rejoin-stage initial 0")
            .And.Contain("seed=seed-one tile=17").And.Contain("role=counselor pawn=7 damage=Burn")
            .And.Not.Contain("host-ran-ahead"));
    }

    [TestCase("")]
    [TestCase("broken")]
    public void RejoinRequestCarriesTheAttemptAndCompletedCases(string failedCase)
    {
        var payload = new Multiplayer.Client.HskQuicktestRejoinRequest(4, failedCase, new[] { "first", "second", "first" }).Encode();

        Assert.That(Multiplayer.Client.HskQuicktestRejoinRequest.TryDecode(payload, 4, out var request), Is.True);
        Assert.That(request.FailedCase, Is.EqualTo(failedCase));
        Assert.That(request.Reported, Is.EqualTo(new[] { "first", "second" }));
        Assert.That(Multiplayer.Client.HskQuicktestRejoinRequest.TryDecode(payload, 5, out _), Is.False);
        Assert.That(Multiplayer.Client.HskQuicktestRejoinRequest.TryDecode("4\n", 4, out _), Is.False);
    }

    [Test]
    public void RecoveryRetainsOnlyMutuallyFinishedCasesAndRebuildsPreviouslySuccessfulSetup()
    {
        var retained = Multiplayer.Client.HskQuicktestResumePlan.Retained(
            new[] { "first", "ce-melee-equipment", "host-ahead" },
            new[] { "first", "ce-melee-equipment" }, new[] { "broken" }).ToHashSet();
        var failed = new HashSet<string> { "broken" };
        Assert.That(retained, Is.EquivalentTo(new[] { "first", "broken", "ce-melee-equipment" }));
        Assert.That(Multiplayer.Client.HskQuicktestResumePlan.RunCommand("first", retained, failed), Is.False);
        Assert.That(Multiplayer.Client.HskQuicktestResumePlan.RunCommand("broken", retained, failed), Is.False);
        Assert.That(Multiplayer.Client.HskQuicktestResumePlan.RunCommand("ce-melee-equipment", retained, failed), Is.True);
        Assert.That(Multiplayer.Client.HskQuicktestResumePlan.RunCommand("host-ahead", retained, failed), Is.True);
    }

    [Test]
    public void FullQuicktestStopsAtFailedOfflinePreparation()
    {
        PrepareProfile();
        using var output = new StringWriter();
        int result = Quicktest.Run(sandbox, new[] { "--test-all", "--no-pause" }, output,
            _ => throw new AssertionException("The game started before offline checks completed."), (_, _, _) => 1);
        Assert.That(result, Is.EqualTo(1), output.ToString());
    }

    [TestCase("Host", "-hsk-lab-autohost=123-45-6", false)]
    [TestCase("Client", "-hsk-lab-autojoin=123-45-6", false)]
    [TestCase("Host", "-hsk-lab-autohost=123-45-6", true)]
    [TestCase("Client", "-hsk-lab-autojoin=123-45-6", true)]
    public void QuicktestStartRecordsTheProcessItLaunchedForTheRequestedRole(string role, string tokenArgument, bool full)
    {
        PrepareProfile();
        var game = Quicktest.CreateLaunch(run, role, token: "123-45-6", full: full);
        var launch = game.StartInfo();
        Quicktest.RecordIdentity(game, "123-45-6", new QuicktestWindows.ProcessIdentity(4824, 638996823234599224));
        var identity = QuicktestWindows.ReadIdentity(File.ReadAllText(Path.Combine(run, role, "Quicktest-Window.pid")), "123-45-6");
        Assert.That(identity?.Id, Is.EqualTo(4824));
        Assert.That(identity!.StartTicks, Is.EqualTo(638996823234599224));
        Assert.That(launch.ArgumentList, Does.Contain(tokenArgument).And.Contain($"-username=Lab{role}"));
        Assert.That(launch.ArgumentList, Does.Contain($"-savedatafolder={Path.Combine(run, role).Replace('\\', '/')}"));
        Assert.That(launch.ArgumentList, Does.Contain(Path.Combine(run, role, "Player.log")));
        Assert.That(launch.ArgumentList.Contains("-quicktest"), Is.EqualTo(role == "Host"));
        Assert.That(launch.ArgumentList.Contains("-hsk-lab-test-all=123-45-6"), Is.EqualTo(full));
    }

    [Test]
    public void KeepsOnlyNewestNumberedDesyncArchivePerRole()
    {
        PrepareProfile();
        var older = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        foreach (var role in new[] { "Host", "Client" })
        {
            WriteRunFixture($"{role}/MpDesyncs/Desync-99.zip", "older report");
            WriteRunFixture($"{role}/MpDesyncs/Desync-01.zip", "latest report");
            WriteRunFixture($"{role}/MpDesyncs/Desync-notes.zip", "unrelated archive");
            File.SetLastWriteTimeUtc(Path.Combine(run, role, "MpDesyncs", "Desync-99.zip"), older);
            File.SetLastWriteTimeUtc(Path.Combine(run, role, "MpDesyncs", "Desync-01.zip"), older.AddDays(1));
        }
        Assert.That(RunQuicktest(), Is.Zero);
        foreach (var role in new[] { "Host", "Client" })
            Assert.That(Directory.GetFiles(Path.Combine(run, role, "MpDesyncs")).Select(Path.GetFileName),
                Is.EquivalentTo(new[] { "Desync-01.zip", "Desync-notes.zip" }), role);
    }

    [Test]
    public void PrepareExcludesRocketManFromMultiplayerAndKeepsItInSolo()
    {
        WriteFixture("fixture-game/Version.txt", "1.5.4409 rev1118");
        WriteFixture("fixture-game/RimWorldWin64_Data/Managed/Assembly-CSharp.dll", "assembly placeholder");
        WriteFixture(".lab/mp-release/Multiplayer/1.5/AssembliesCustom/Multiplayer.dll", "assembly placeholder");
        WriteFixture("fixture-hsk/Config/Prefs.xml", "<PrefsData/>");
        WriteFixture("fixture-hsk/Mods/Harmony/About/About.xml", "<ModMetaData><packageId>brrainz.harmony</packageId></ModMetaData>");
        WriteFixture("fixture-hsk/Mods/RocketMan/About/About.xml", "<ModMetaData><packageId>Krkr.RocketMan</packageId></ModMetaData>");
        WriteFixture("fixture-hsk/ModsConfig.xml", "<ModsConfigData><version/><activeMods><li>brrainz.harmony</li><li>ludeon.rimworld</li><li>Krkr.RocketMan</li></activeMods></ModsConfigData>");
        WriteFixture(".lab/r/HSK-earlier/manifest.json", "{}");
        WriteFixture(".lab/r/HSK-earlier/Host/Saves/colony.rws", "host save");
        WriteFixture(".lab/r/HSK-earlier/Client/MpReplays/colony.zip", "client replay");

        int code = new LabCommands(sandbox).Execute("Prepare", new[] { "-Run", "quicktest",
            "-GameRoot", Path.Combine(sandbox, "fixture-game"), "-HskRoot", Path.Combine(sandbox, "fixture-hsk"), "-SavesFromRun", "earlier" });
        Assert.That(code, Is.Zero);
        foreach (var role in new[] { "Host", "Client" })
            Assert.That(ReadMods(role), Is.EqualTo(new[] { "brrainz.harmony", "ludeon.rimworld", "rwmt.multiplayer" }));
        Assert.That(ReadMods("Solo"), Is.EqualTo(new[] { "brrainz.harmony", "ludeon.rimworld", "krkr.rocketman" }));
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(run, "manifest.json")));
        Assert.That(manifest.RootElement.GetProperty("multiplayerExcludedMods").EnumerateArray().Select(mod => mod.GetString()),
            Is.EqualTo(new[] { "krkr.rocketman" }));
        Assert.That(File.Exists(Path.Combine(run, "game", "Mods", "RocketMan", "About", "About.xml")));
        Assert.That(File.ReadAllText(Path.Combine(run, "Host", "Saves", "colony.rws")), Is.EqualTo("host save"));
        Assert.That(File.ReadAllText(Path.Combine(run, "Client", "MpReplays", "colony.zip")), Is.EqualTo("client replay"));
        Assert.That(File.Exists(Path.Combine(run, "Client", "Saves", "colony.rws")), Is.False);
    }

    [Test]
    public void DoesNotSignalReadinessWhenHostFailsAfterAnEarlierRun()
    {
        PrepareProfile();
        WriteRunFixture("Quicktest-Ready.txt", "previous-run\r\n");
        var roles = new List<string>();
        using var output = new StringWriter();
        int result = Quicktest.Run(sandbox, new[] { "--no-pause" }, output, game =>
        {
            roles.Add(game.Role);
            SimulateLaunch(game, ready: false);
            return null;
        });
        Assert.That(result, Is.EqualTo(1), output.ToString());
        Assert.That(output.ToString(), Does.Contain("Quicktest startup failed"));
        Assert.That(roles, Is.EqualTo(new[] { "Host", "Client" }));
        Assert.That(File.ReadAllText(Path.Combine(run, "Quicktest-Ready.txt")), Is.EqualTo("previous-run\r\n"));
    }

    [Test]
    public void KillStopsAllAndOnlyRimWorldProcessesAndClosesTheMonitor()
    {
        using var output = new StringWriter();
        Assert.That(Quicktest.RunConsoleCommand("exit", _ => throw new AssertionException("Exit stopped a game."), output), Is.True);
        Assert.That(Quicktest.RunConsoleCommand("kill", names =>
        {
            Assert.That(names, Is.EquivalentTo(new[] { "RimWorldWin64", "RimWorldWin", "RimWorld" }));
            return true;
        }, output), Is.True);
    }

    [Test]
    public void RequiresPreparedProfileBeforeStartingHost()
    {
        PrepareProfile();
        File.Delete(Path.Combine(run, "Client", "Config", "ModsConfig.xml"));
        Assert.Throws<InvalidOperationException>(() => Quicktest.Run(sandbox, new[] { "--no-pause" }, TextWriter.Null,
            _ => throw new AssertionException("Started the host with an incomplete profile.")));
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
        if (logContents != null)
            WriteRunFixture("Client/Player.log", logContents.Replace("\n", "\r\n") + "\r\n");
        var (code, output) = await RunBatch(@"lab\Test-HSK.cmd quicktest");
        Assert.That(code, Is.EqualTo(expectedCode), output);
        Assert.That(output, Does.Contain(expectedOutput));
    }

    [Test]
    public async Task ChecksHostPatchFailuresEvenWhenTheClientLoadedTheGame()
    {
        WriteRunFixture("Host/Player.log", "FAIL: Multiplayer.Client.Patches.HskWreckSalvagePatch\r\n");
        WriteRunFixture("Client/Player.log", $"{Connected}\r\n{Loaded}\r\n");
        var (code, output) = await RunBatch(@"lab\Test-HSK.cmd quicktest");
        Assert.That(code, Is.EqualTo(1), output);
        Assert.That(output, Does.Contain("startup patch failed").And.Contain(@"Host\Player.log"));
    }

    [TestCase("40/3", "PASS aa", 0, "PASS after-ticks aa")]
    [TestCase("40/3", "PASS bb", 1, "FAIL after-ticks")]
    [TestCase("40/3", "FAIL bad-state", 1, "FAIL after-ticks")]
    [TestCase("40/3", "SKIP map-paused", 1, "FAIL after-ticks")]
    [TestCase("40/3", null, 2, "PENDING after-ticks")]
    [TestCase("41/3", "PASS aa", 2, "Waiting for the same smoke run")]
    public void ChecksSmokeLogs(string clientId, string? clientFinal, int expectedCode, string expectedOutput)
    {
        WriteSmokeLog("Host", "40/3", "PASS aa");
        WriteSmokeLog("Client", clientId, clientFinal);
        using var liveLog = File.Open(Path.Combine(run, "Client", "Player.log"), FileMode.Append, FileAccess.Write, FileShare.Read);
        using var output = new StringWriter();
        Assert.That(SmokeReport.Compare(run, output), Is.EqualTo(expectedCode), output.ToString());
        Assert.That(output.ToString(), Does.Contain(expectedOutput));
        if (expectedCode == 0)
            Assert.That(output.ToString(), Does.Contain("SKIP turret-mode"));
    }

    [TestCase("other-check", "PASS bb", "PASS", 0, "summary host=PASS")]
    [TestCase("other-check", "PASS cc", "PASS", 1, "FAIL other-check")]
    [TestCase("after-ticks", "PASS bb", "PASS", 1, "FAIL test plan")]
    [TestCase("other-check", "FAIL multiplayer-desynced", "FAIL", 1, "FAIL other-check")]
    [TestCase("other-check", "PASS bb", null, 2, "summary host=PASS")]
    public void ComparesTheDeclaredSmokeRunAndItsFinalSummary(
        string clientCheck, string clientEvidence, string? clientSummary, int expectedCode, string expectedOutput)
    {
        WritePlannedSmokeLog("Host", "other-check", "PASS bb", "PASS");
        WritePlannedSmokeLog("Client", clientCheck, clientEvidence, clientSummary);
        using var output = new StringWriter();
        Assert.That(SmokeReport.Compare(run, output), Is.EqualTo(expectedCode), output.ToString());
        Assert.That(output.ToString(), Does.Contain(expectedOutput));
    }

    [TestCase("--test-all --no-pause")]
    [TestCase("--test-all --skip-passed --no-pause")]
    public async Task LauncherRoutesTheFullRunThroughTheNativeLabCommand(string arguments)
    {
        WriteFixture("lab/Lab.cmd", "@echo off\r\necho %*\r\nexit /b 2\r\n");
        var (code, output) = await RunBatch($"Start-HSK-Host+Client.cmd {arguments}");
        Assert.That(code, Is.EqualTo(2), output);
        Assert.That(output.Trim(), Is.EqualTo("quicktest " + arguments));
    }

    [Test]
    public async Task LabLauncherLeavesBuildOutputsWritableWhileRunning()
    {
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Lab.cmd"), Path.Combine(sandbox, "lab", "Lab.cmd"));
        WriteFixture("lab/tools/HskLab/HskLab.Cli.csproj",
            "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net6.0</TargetFramework><OutputType>Exe</OutputType></PropertyGroup></Project>");
        WriteFixture("lab/tools/HskLab/Program.cs", @"
var output = System.IO.Path.Combine(args[0], ""lab"", ""tools"", ""HskLab"", ""bin"", ""Release"", ""net6.0"", ""HskLab.Cli.dll"");
using var writable = System.IO.File.Open(output, System.IO.FileMode.Open, System.IO.FileAccess.ReadWrite, System.IO.FileShare.None);
System.Console.WriteLine(""Tool build output is writable"");
return 3;");

        var (code, output) = await RunBatch(@"lab\Lab.cmd quicktest");
        Assert.That(code, Is.EqualTo(3), output);
        Assert.That(output, Does.Contain("Tool build output is writable"));
        Assert.That(Directory.GetFileSystemEntries(Path.Combine(sandbox, ".lab", "cli-sessions")), Is.Empty);
    }

    private void PrepareProfile()
    {
        WriteRunFixture("game/RimWorldWin64.exe", "fixture");
        WriteRunFixture("manifest.json", "{\"patches\": [\"0007-wire-parallel-quicktest.patch\"]}");
        WriteRunFixture("Host/Config/ModsConfig.xml", "<ModsConfigData/>");
        WriteRunFixture("Client/Config/ModsConfig.xml", "<ModsConfigData/>");
        WriteRunFixture("Host/Config/Prefs.xml", "<PrefsData><devMode>True</devMode></PrefsData>");
    }

    private int RunQuicktest() => Quicktest.Run(sandbox, new[] { "--no-pause" }, TextWriter.Null, game =>
    {
        SimulateLaunch(game);
        return null;
    });

    private static string Token(Quicktest.GameLaunch game) =>
        game.Arguments.Single(arg => arg.StartsWith("-hsk-lab-autohost=", StringComparison.Ordinal) ||
            arg.StartsWith("-hsk-lab-autojoin=", StringComparison.Ordinal)).Split('=')[1];

    private void SimulateLaunch(Quicktest.GameLaunch game, bool ready = true)
    {
        if (game.Role == "Host")
            File.WriteAllLines(game.Log, new[] { $"-hsk-lab-autohost={Token(game)}",
                ready ? "Server started." : "HSK Lab quicktest could not start its local server." });
        else if (ready)
            File.WriteAllText(Path.Combine(run, "Quicktest-Ready.txt"), Token(game));
    }

    private void WritePlannedSmokeLog(string role, string check, string evidence, string? summary)
    {
        var rows = new List<string>
        {
            "HSK_SMOKE 40/3 other-check FAIL stale-result",
            "HSK_SMOKE 40/3 summary FAIL passed=0,failed=1,skipped=0",
            $"HSK_SMOKE 40/3 begin RUNNING {check}",
            $"HSK_SMOKE 40/3 {check} {evidence}",
        };
        if (summary != null)
            rows.Add($"HSK_SMOKE 40/3 summary {summary} finished");
        WriteRunFixture($"{role}/Player.log", string.Join("\n", rows));
    }

    private void WriteSmokeLog(string role, string id, string? final)
    {
        var rows = new List<string>
        {
            "HSK_SMOKE 20/3 after-ticks FAIL stale-result",
            $"HSK_SMOKE {id} pawns PASS aa",
            $"HSK_SMOKE {id} buildings PASS aa",
            $"HSK_SMOKE {id} drug-policy PASS aa",
            $"HSK_SMOKE {id} wreck-eligibility PASS aa",
            $"HSK_SMOKE {id} turret-mode SKIP no-ce-turret",
        };
        if (final != null)
            rows.Add($"HSK_SMOKE {id} after-ticks {final}");
        WriteRunFixture($"{role}/Player.log", string.Join("\n", rows));
    }

    private void WriteRunFixture(string relative, string contents) => Write(Path.Combine(run, relative), contents);
    private void WriteFixture(string relative, string contents) => Write(Path.Combine(sandbox, relative), contents);
    private string[] ReadMods(string role) => XElement.Load(Path.Combine(run, role, "Config", "ModsConfig.xml"))
        .Element("activeMods")!.Elements("li").Select(mod => mod.Value).ToArray();

    private static void Write(string path, string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, contents);
    }

    private async Task<(int ExitCode, string Output)> RunBatch(string command)
    {
        var info = new ProcessStartInfo("cmd.exe", $"/d /c call {command}")
        {
            WorkingDirectory = sandbox,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        using var process = Process.Start(info)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
            throw;
        }
        return (process.ExitCode, (await stdout) + (await stderr));
    }
}
