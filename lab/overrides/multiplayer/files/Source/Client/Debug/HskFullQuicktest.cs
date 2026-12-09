using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using Multiplayer.API;
using Multiplayer.Client.AsyncTime;
using Multiplayer.Client.Patches;
using Multiplayer.Common;
using RimWorld;
using UnityEngine;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskFullQuicktest
{
    private static readonly string token = ReadToken();
    private static readonly HashSet<string> reported = new();
    private static readonly HashSet<string> passed = new();
    private static readonly HashSet<string> skipped = new();
    private static readonly Dictionary<int, (string[] Passes, string[] Skips)> reviews = new();
    private static bool sendReview;
    private static bool retried;
    private static string[] retryKeep;
    private static readonly Dictionary<int, string> covered = new();
    private static HashSet<string> retained = new();
    private static HashSet<string> failedCases = new();
    private static HashSet<string> reusedPasses = new();
    private static int phase = -1;
    private static int attempt = -1;
    private static int recoveries;
    private static int stalledRecoveries;
    private static bool requested;
    private static bool phaseDone;
    private static bool failed;
    private static bool recovering;
    private static bool finished;
    private static bool closePromptShown;
    private static string interrupted;
    private static HashSet<string> previousArchives = new();
    private static bool rejoinInFlight;
    private static HskQuicktestRejoinRequest readyRejoin;
    private static int homeMapId = -1;
    private static string rejoinStage;
    private static float lastActivity = -1;
    private static string status = "Waiting for host and client";
    private static int total;
    private static HskFixtureLanding landing;
    private static float landingStarted;
    private static TimeSpeed? pendingLandingSpeed;
    private static int landingSampleTick = -1;
    private static int landingRecoveries;
    private static HskFixtureLanding.State landingState;
    private static bool resultsCreated;
    private static float nextFactionRequest;

    private static string PhaseName => phase <= 0 ? "initial" : "rejoin";
    internal static bool Active => token != null && !finished;
    internal static bool ProbeHostInspector => Active && phase == 0 && phaseDone && Multiplayer.LocalServer != null;
    internal static string UiCheckMarker => $"HSK_UI_CHECK {token}";
    internal static bool AwaitingRecovery => recovering;
    internal static HashSet<string> Retained => retained;
    internal static HashSet<string> FailedCases => failedCases;
    internal static HashSet<string> ReusedPasses => reusedPasses;
    internal static bool Scheduled(string name) => HskQuicktestResumePlan.Scheduled(name, reusedPasses, retained, failedCases);
    internal static string CoverageFile => phase < 0 ? null : $"HSK-CommandCoverage-{token}-{PhaseName}.tsv";

    internal static void PublishResult(string line, bool warning = false)
    {
        if (token != null)
        {
            try
            {
                var path = Path.Combine(GenFilePaths.SaveDataFolderPath, "Quicktest-Results.txt");
                using var stream = new FileStream(path, resultsCreated ? FileMode.Append : FileMode.Create,
                    FileAccess.Write, FileShare.ReadWrite);
                using (var writer = new StreamWriter(stream))
                {
                    if (!resultsCreated) writer.WriteLine($"HSK_RESULTS {token}");
                    writer.WriteLine(line);
                }
                resultsCreated = true;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Log.Warning($"HSK Quicktest could not publish results: {error.Message}");
            }
        }
        if (warning) Log.Warning(line);
        else Log.Message(line);
    }

    private static string ReadToken() =>
        GenCommandLine.TryGetCommandLineArg("hsk-lab-test-all", out var value) && Regex.IsMatch(value, @"^\d+-\d+-\d+$") &&
        ((GenCommandLine.TryGetCommandLineArg("hsk-lab-autohost", out var host) && host == value) ||
         (GenCommandLine.TryGetCommandLineArg("hsk-lab-autojoin", out var client) && client == value)) ? value : null;

    internal static void Update()
    {
        if (token == null) return;
        if (!finished && Log.ReachedMaxMessagesLimit)
            Log.ResetMessageCount();
        if (finished || phase == 1 && phaseDone && !recovering)
        {
            UpdateClosePrompt();
            if (finished) return;
        }
        if (lastActivity < 0) Touch();
        ObserveRejoinStage();
        bool waitingToRejoin = rejoinInFlight || recovering || phase == 0 && phaseDone;
        if (Time.realtimeSinceStartup - lastActivity >= (waitingToRejoin ? 180 : 600))
        {
            Finish(waitingToRejoin ? "rejoin-timeout" : "timeout");
            return;
        }
        if (Multiplayer.Client?.State != ConnectionStateEnum.ClientPlaying || TickPatch.Simulating ||
            Current.Game == null || Multiplayer.GameComp?.debugMode != true)
            return;

        if (sendReview && !recovering && Multiplayer.ShouldSync && TwoPlayersReady)
        {
            sendReview = false;
            ReviewAttempt(token, attempt, Multiplayer.session.playerId, passed.OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                skipped.OrderBy(x => x, StringComparer.Ordinal).ToArray());
        }
        // Guests enter a multifaction server as spectators. Use the ordinary Join action before starting the suite.
        if (attempt < 0 && Multiplayer.GameComp.multifaction && TwoPlayersReady)
        {
            var host = Multiplayer.session.players.FirstOrDefault(player => player.id == 0);
            if (host == null) return;
            if (Multiplayer.session.players.Any(player => !player.IsArbiter && player.factionId != host.factionId))
            {
                if (Multiplayer.LocalServer == null && Time.realtimeSinceStartup >= nextFactionRequest)
                {
                    nextFactionRequest = Time.realtimeSinceStartup + 2f;
                    Multiplayer.Client.Send(Packets.Client_SetFaction, Multiplayer.session.playerId, host.factionId);
                }
                return;
            }
        }
        if (Multiplayer.LocalServer == null && !recovering && !rejoinInFlight && phaseDone && phase == 0 && interrupted == null)
            RequestRejoin();

        if (attempt == -1 && TwoPlayersReady)
            status = "Waiting for the starting colonists to land";

        if (Multiplayer.LocalServer != null && !requested && Multiplayer.ShouldSync && TwoPlayersReady)
        {
            if (readyRejoin is { } request && SelectTestMap())
            {
                readyRejoin = null;
                ContinueAfterRejoin(request);
            }
            else if (retryKeep != null && !recovering && SelectTestMap())
            {
                requested = true;
                StartPhase(token, phase, attempt + 1, retryKeep, failedCases.OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                    reusedPasses.OrderBy(x => x, StringComparer.Ordinal).ToArray());
            }
            else if (attempt == -1 && SelectTestMap())
                WaitForLanding(TestMap);
        }
    }

    private static (int Colonists, int Hazards) LandingSnapshot(Map map) =>
        (map.mapPawns.FreeColonistsSpawned.Count,
            HskCommandFixtures.CoreSkyfallers(map).Count() + map.listerThings.ThingsOfDef(ThingDefOf.Explosion).Count);

    private static void WaitForLanding(Map map)
    {
        var mapTime = map.AsyncTime();
        int tick = mapTime.mapTicks;
        if (landing == null)
        {
            landing = new HskFixtureLanding(tick);
            landingStarted = Time.realtimeSinceStartup;
            homeMapId = map.uniqueID;
        }
        if (landingSampleTick < 0 || tick - landingSampleTick >= 10)
        {
            var (colonists, hazards) = LandingSnapshot(map);
            landingSampleTick = tick;
            landingState = landing.Observe(tick, colonists, hazards);
        }

        ITickable clock = Multiplayer.GameComp.asyncTime ? mapTime : Multiplayer.AsyncWorldTime;
        if (pendingLandingSpeed == clock.DesiredTimeSpeed)
            pendingLandingSpeed = null;
        void SetSpeed(TimeSpeed speed)
        {
            if (Multiplayer.GameComp.IsLowestWins || clock.DesiredTimeSpeed == speed || pendingLandingSpeed == speed)
                return;
            pendingLandingSpeed = speed;
            MpTimeControls.SendTimeChange(clock, speed);
        }

        if (landingState == HskFixtureLanding.State.Timeout || Time.realtimeSinceStartup - landingStarted >= 90f)
        {
            SetSpeed(TimeSpeed.Paused);
            requested = true;
            StopForLandingTimeout(token);
        }
        else if (landingState == HskFixtureLanding.State.Ready)
        {
            if (clock.DesiredTimeSpeed != TimeSpeed.Paused)
                SetSpeed(TimeSpeed.Paused);
            else
            {
                requested = true;
                StartPhase(token, 0, 0, Array.Empty<string>(), Array.Empty<string>(), ReadReusablePasses());
            }
        }
        else if (clock.DesiredTimeSpeed == TimeSpeed.Paused)
            SetSpeed(TimeSpeed.Fast);
    }

    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void StopForLandingTimeout(string launchToken)
    {
        if (!Multiplayer.ExecutingCmds || !Active || launchToken != token || attempt != -1 || Multiplayer.MapContext is not { } map)
            return;
        LogLanding(map, "timeout");
        Finish("landing-timeout");
    }

    private static void LogLanding(Map map, string result)
    {
        var (colonists, hazards) = LandingSnapshot(map);
        PublishResult($"HSK_FULL {token} fixture-landing {result} map-tick={map.AsyncTime().mapTicks} colonists={colonists}/{HskFixtureLanding.RequiredColonists} hazards={hazards}");
    }

    internal static bool TwoPlayersReady => Multiplayer.session?.players.Count(
        player => !player.IsArbiter && player.status == PlayerStatus.Playing) == 2;

    internal static void WaitForPeer()
    {
        recovering = true;
        status = "Waiting for reconnect";
    }

    internal static void LiveChecks() => status = "Checking live gameplay";

    internal static void Plan(int count)
    {
        total = count + retained.Count + reusedPasses.Count;
        status = "Running scenarios";
        Touch();
    }

    internal static void CaseFinished(string name, string result)
    {
        reported.Add(name);
        if (result == "PASS") passed.Add(name);
        else passed.Remove(name);
        if (result == "SKIP") skipped.Add(name);
        else skipped.Remove(name);
        Touch();
    }

    internal static string[] MissingResults(IEnumerable<string> plan) =>
        plan.Except(reported).OrderBy(name => name, StringComparer.Ordinal).ToArray();

    internal static void RecordCoverage(Dictionary<int, string> entries)
    {
        foreach (var pair in entries)
            if (!retained.Contains(pair.Value))
                covered[pair.Key] = pair.Value;
        if (CoverageFile is { } file)
            HskCommandInventory.WriteCoverage(file, covered);
    }

    internal static void OnDesync(string scenario)
    {
        if (!Active || Multiplayer.LocalServer != null) return;
        interrupted = phase < 0 ? HskQuicktestRejoinRequest.LandingDesync : scenario;
        rejoinInFlight = false;
        recovering = true;
        phaseDone = false;
        failed = true;
        status = "Saving desync diagnostics";
        previousArchives = DesyncArchives().ToHashSet();
        Touch();
        PublishResult($"HSK_FULL {token} desync {PhaseName} {attempt} {interrupted}", warning: true);
    }

    private static void RequestRejoin()
    {
        try
        {
            var request = new HskQuicktestRejoinRequest(attempt, interrupted ?? "", passed.ToArray());
            File.WriteAllText(RejoinRequestFile, request.Encode());
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
        {
            Log.Error($"HSK Quicktest could not publish the rejoin request: {error.Message}");
            Finish("rejoin-request-failed");
            return;
        }
        if (!Rejoiner.DoRejoin()) return;
        rejoinInFlight = true;
        recovering = true;
        status = interrupted == null ? "Loading checkpoint" : "Reconnecting after desync";
        PublishResult($"HSK_FULL {token} rejoin-request {PhaseName} {attempt}");
        Touch();
    }

    private static string RejoinRequestFile =>
        Path.Combine(GenFilePaths.SaveDataFolderPath, "..", $"Quicktest-Rejoin-{token}.txt");

    private static bool SelectTestMap()
    {
        var map = TestMap;
        if (map == null) return false;
        if (Find.CurrentMap != map)
            Current.Game.CurrentMap = map;
        return true;
    }

    internal static Map TestMap => homeMapId < 0 ? Find.CurrentMap ?? Find.Maps.FirstOrDefault() :
        Find.Maps.FirstOrDefault(map => map.uniqueID == homeMapId);

    private static void ObserveRejoinStage()
    {
        if (!rejoinInFlight) return;
        string stage = $"{Multiplayer.Client?.State} simulating={TickPatch.Simulating} hasGame={Current.Game != null}";
        if (stage == rejoinStage) return;
        rejoinStage = stage;
        PublishResult($"HSK_FULL {token} rejoin-stage {PhaseName} {attempt} {stage} tick={TickPatch.Timer}/{TickPatch.tickUntil}");
        Touch();
    }

    [HarmonyPatch(typeof(DesyncedWindow), nameof(DesyncedWindow.WindowUpdate))]
    private static class RejoinAfterArchive
    {
        static void Postfix(bool ___infoWritten)
        {
            if (!Active || interrupted == null || rejoinInFlight || !___infoWritten) return;
            var archives = DesyncArchives().Where(path => !previousArchives.Contains(path)).ToArray();
            PublishResult($"HSK_FULL {token} archive {PhaseName} {attempt} {(archives.Length == 0 ? "missing" : string.Join(",", archives))}");
            if (Multiplayer.session?.desynced == true && TickPatch.Simulating)
                TickPatch.ClearSimulating();
            RequestRejoin();
        }
    }

    private static string[] DesyncArchives()
    {
        try
        {
            return Directory.Exists(Multiplayer.DesyncsDir)
                ? Directory.GetFiles(Multiplayer.DesyncsDir, "Desync-*.zip").Select(Path.GetFileName).ToArray()
                : Array.Empty<string>();
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }

    [HarmonyPatch(typeof(WorldData), nameof(WorldData.PrepareDesyncRejoin))]
    private static class FreshPlannedCheckpoint
    {
        static void Prefix(WorldData __instance, int? revisionAtDesync, bool isHost)
        {
            if (Active && !isHost && revisionAtDesync == null)
                __instance.TryStartJoinPointCreation(force: true);
        }
    }

    [HarmonyPatch(typeof(ServerPlayer), nameof(ServerPlayer.UpdateStatus))]
    private static class NativeWorldReady
    {
        static void Postfix(ServerPlayer __instance, PlayerStatus newStatus)
        {
            if (token != null && newStatus == PlayerStatus.Playing && !__instance.IsHost && __instance.Username == "LabClient")
                OnMainThread.Enqueue(ReadPeerRejoin);
        }
    }

    private static void ReadPeerRejoin()
    {
        if (!Active || Multiplayer.LocalServer == null || requested && attempt >= 0) return;
        try
        {
            if (!File.Exists(RejoinRequestFile) ||
                !HskQuicktestRejoinRequest.TryDecode(File.ReadAllText(RejoinRequestFile), attempt, out var request))
                return;
            readyRejoin = request;
            if (attempt == -1)
            {
                requested = false;
                File.Delete(RejoinRequestFile);
            }
            PublishResult($"HSK_FULL {token} world-ready {PhaseName} {attempt}");
            Touch();
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
        {
            Log.Error($"HSK Quicktest could not read the rejoin request: {error.Message}");
        }
    }

    private static void ContinueAfterRejoin(HskQuicktestRejoinRequest request)
    {
        if (attempt == -1)
        {
            failed = true;
            if (++landingRecoveries >= 2)
            {
                requested = true;
                Abort(token);
                return;
            }
            landing = null;
            landingSampleTick = -1;
            pendingLandingSpeed = null;
            PublishResult($"HSK_FULL {token} fixture-landing resumed-after-reconnect");
            return;
        }
        string failedCase = request.FailedCase;
        int nextPhase = phase;
        string[] keep;
        string[] blocked;
        if (failedCase.Length == 0)
        {
            if (phase != 0) return;
            nextPhase = 1;
            keep = Array.Empty<string>();
            blocked = Array.Empty<string>();
        }
        else
        {
            blocked = failedCases.Append(failedCase).Distinct().ToArray();
            keep = HskQuicktestResumePlan.Retained(passed, request.Reported, blocked);
            stalledRecoveries = keep.Length > retained.Count ? 0 : stalledRecoveries + 1;
            if (++recoveries > 16 || stalledRecoveries >= 2)
            {
                requested = true;
                Abort(token);
                return;
            }
        }
        HskDesyncSmoke.Suspend();
        recovering = true;
        requested = true;
        PublishResult($"HSK_FULL {token} phase-queued {PhaseName} {attempt + 1} map={homeMapId}");
        StartPhase(token, nextPhase, attempt + 1, keep, blocked, reusedPasses.OrderBy(name => name, StringComparer.Ordinal).ToArray());
    }

    private static string[] ReadReusablePasses()
    {
        if (!GenCommandLine.TryGetCommandLineArg("hsk-lab-skip-passed", out var launchToken) || launchToken != token)
            return Array.Empty<string>();

        try
        {
            var path = Path.Combine(GenFilePaths.SaveDataFolderPath, "..", HskQuicktestPassPlan.FileName);
            return HskCommandScenarios.ReusableCases(HskQuicktestPassPlan.Read(token, File.ReadAllLines(path)));
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
        {
            Log.Warning($"HSK Quicktest could not read the previous passes. Running the full suite. {error.Message}");
            return Array.Empty<string>();
        }
    }

    [SyncMethod(debugOnly = true)]
    private static void Abort(string launchToken)
    {
        if (!Multiplayer.ExecutingCmds || !Active || launchToken != token) return;
        HskDesyncSmoke.Suspend();
        failed = true;
        Finish("recovery-stalled");
    }

    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void StartPhase(string launchToken, int nextPhase, int nextAttempt, string[] keep, string[] blocked, string[] reuse)
    {
        if (!Multiplayer.ExecutingCmds || !Active || launchToken != token || nextAttempt != attempt + 1 ||
            nextPhase < phase || nextPhase > 1 || Multiplayer.MapContext is not { } map || TickPatch.Simulating)
            return;

        if (nextPhase == 0 && nextAttempt == 0)
        {
            var (colonists, hazards) = LandingSnapshot(map);
            if (colonists < HskFixtureLanding.RequiredColonists || hazards != 0)
            {
                requested = false;
                landingSampleTick = map.AsyncTime().mapTicks;
                if (landing != null)
                    landingState = landing.Observe(landingSampleTick, colonists, hazards);
                LogLanding(map, "resumed");
                return;
            }
        }

        HskDesyncSmoke.Suspend();
        bool isRecovery = nextPhase == phase;
        if (!isRecovery) retried = false;
        reviews.Clear();
        retryKeep = null;
        sendReview = false;
        if (!isRecovery) covered.Clear();
        phase = nextPhase;
        attempt = nextAttempt;
        homeMapId = map.uniqueID;
        requested = false;
        rejoinInFlight = false;
        rejoinStage = null;
        OnMainThread.Enqueue(() =>
        {
            if (Active && Current.Game != null)
                SelectTestMap();
        });
        retained = keep.ToHashSet();
        reusedPasses = reuse.Length == 0 ? new() : HskCommandScenarios.ReusableCases(reuse).ToHashSet();
        reported.Clear();
        reported.UnionWith(retained);
        failedCases = blocked.ToHashSet();
        passed.Clear();
        passed.UnionWith(retained.Except(failedCases));
        skipped.Clear();
        failed |= blocked.Length != 0;
        phaseDone = false;
        recovering = false;
        interrupted = null;
        status = "Preparing fixtures";
        Touch();
        PublishResult(FormattableString.Invariant($"HSK_FULL {token} attempt {PhaseName} {attempt} {TickPatch.Timer}/{map.uniqueID}"));
        PublishResult($"HSK_FULL {token} review-required {PhaseName} {attempt}");
        if (reusedPasses.Count != 0)
            PublishResult($"HSK_FULL {token} reused {PhaseName} {attempt} count={reusedPasses.Count}");
        if (nextPhase == 0 && nextAttempt == 0)
            LogLanding(map, "ready");
        PublishResult(FormattableString.Invariant($"HSK_FULL {token} fixture-context {PhaseName} {attempt} seed={Find.World.info.seedString} tile={map.Tile} map-tick={map.AsyncTime().mapTicks} map-rng={map.AsyncTime().randState:X16}"));
        try
        {
            foreach (var player in Multiplayer.GameComp.playerData.Where(pair => pair.Value.godMode).OrderBy(pair => pair.Key))
                Multiplayer.GameComp.SetGodMode(player.Key, false);
            fixtures?.ClearForRepeat(map);
            fixtures = HskCommandFixtures.PrepareFull(map, fixtures, reloadedGate: nextPhase == 1,
                report: detail => PublishResult($"HSK_FULL {token} fixture-placement {PhaseName} {attempt} {detail}"));
            HskDesyncSmoke.Begin(CompletePhase, fixtures);
        }
        catch (Exception exception)
        {
            Log.Error($"HSK Full Quicktest fixture setup failed: {exception}");
            failed = true;
            Finish("fixture-setup-failed");
        }
    }

    private static HskFullGameplay fixtures;

    [HarmonyPatch]
    private static class CaptureFixtureInjury
    {
        static System.Reflection.MethodBase TargetMethod() => AccessTools.DeclaredMethod(typeof(Pawn_HealthTracker), "MakeDowned",
            new[] { typeof(DamageInfo?), typeof(Hediff) });

        static bool Prepare() => TargetMethod() != null;

        static void Prefix(Pawn ___pawn, DamageInfo? __0, Hediff __1)
        {
            if (!Active || phaseDone || recovering || fixtures?.FixtureRole(___pawn) is not { } role) return;
            PublishResult(FormattableString.Invariant(
                $"HSK_FULL {token} fixture-injury {PhaseName} {attempt} tick={TickPatch.Timer} role={role} pawn={___pawn.thingIDNumber} job={___pawn.CurJobDef?.defName ?? "none"} damage={__0?.Def?.defName ?? "none"} weapon={__0?.Weapon?.defName ?? "none"} instigator={__0?.Instigator?.thingIDNumber} hediff={__1?.def?.defName ?? "none"} cell={___pawn.Position} roof={___pawn.Map?.roofGrid.RoofAt(___pawn.Position)?.defName ?? "none"}"));
        }
    }

    private static void CompletePhase(string result)
    {
        failed |= result == "FAIL";
        sendReview = true;
        status = "Comparing incomplete scenarios with the other player";
        Touch();
    }

    [SyncMethod(debugOnly = true)]
    private static void ReviewAttempt(string launchToken, int number, int player, string[] passes, string[] skips)
    {
        if (!Multiplayer.ExecutingCmds || !Active || token != launchToken || number != attempt ||
            TickPatch.Simulating || recovering || reviews.ContainsKey(player)) return;
        reviews.Add(player, (passes, skips));
        if (reviews.Count != 2) return;
        var peers = reviews.Values.ToArray();
        var (pending, paired) = HskQuicktestResumePlan.Review(peers[0], peers[1]);
        if (!retried && pending.Length > 0)
        {
            retried = true;
            // Rebuild shared prerequisites along with the case that still needs them.
            retryKeep = HskCommandScenarios.ReusableCases(paired.Concat(reusedPasses), samePhase: true)
                .Except(reusedPasses).Concat(failedCases).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            status = $"Preparing another attempt for {pending.Length} incomplete scenarios";
            PublishResult($"HSK_FULL {token} retry {PhaseName} {attempt} count={pending.Length} cases={string.Join(",", pending)}");
            Touch();
            return;
        }
        PublishResult($"HSK_FULL {token} phase-reviewed {PhaseName} {attempt} outstanding={pending.Length}");
        phaseDone = true;
        status = phase == 0 ? "Waiting for checkpoint reload" : "Collecting test results";
        Touch();
    }

    private static void Touch() => lastActivity = Time.realtimeSinceStartup;

    private static void Finish(string reason, string result = null)
    {
        finished = true;
        recovering = false;
        status = result ?? (failed ? "FAIL" : "INCOMPLETE");
        PublishResult($"HSK_FULL {token} summary {status} {reason}");
    }
}
