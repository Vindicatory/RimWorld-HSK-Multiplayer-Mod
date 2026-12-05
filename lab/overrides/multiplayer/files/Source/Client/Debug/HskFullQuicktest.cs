using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using Multiplayer.API;
using Multiplayer.Client.Patches;
using Multiplayer.Common;
using UnityEngine;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskFullQuicktest
{
    private static readonly string token = ReadToken();
    private static readonly HashSet<string> reported = new();
    private static readonly Dictionary<int, string> covered = new();
    private static HashSet<string> retained = new();
    private static HashSet<string> failedCases = new();
    private static int phase = -1;
    private static int attempt = -1;
    private static int recoveries;
    private static int stalledRecoveries;
    private static bool requested;
    private static bool phaseDone;
    private static bool failed;
    private static bool incomplete;
    private static bool recovering;
    private static bool finished;
    private static bool closePromptShown;
    private static bool finalReadySent;
    private static bool finalReady;
    private static string interrupted;
    private static HashSet<string> previousArchives = new();
    private static Game beforeRejoin;
    private static float lastActivity = -1;
    private static string status = "Waiting for host and client";
    private static int total;

    private static string PhaseName => phase == 0 ? "initial" : "rejoin";
    internal static bool Active => token != null && !finished;
    internal static bool AwaitingRecovery => recovering;
    internal static HashSet<string> Retained => retained;
    internal static HashSet<string> FailedCases => failedCases;
    internal static string CoverageFile => phase < 0 ? null : $"HSK-CommandCoverage-{token}-{PhaseName}.tsv";

    private static string ReadToken() =>
        GenCommandLine.TryGetCommandLineArg("hsk-lab-test-all", out var value) && Regex.IsMatch(value, @"^\d+-\d+-\d+$") &&
        ((GenCommandLine.TryGetCommandLineArg("hsk-lab-autohost", out var host) && host == value) ||
         (GenCommandLine.TryGetCommandLineArg("hsk-lab-autojoin", out var client) && client == value)) ? value : null;

    internal static void Update()
    {
        if (token == null) return;
        if (finished)
        {
            UpdateClosePrompt();
            return;
        }
        if (lastActivity < 0) Touch();
        if (Time.realtimeSinceStartup - lastActivity >= 600)
        {
            Finish("timeout");
            return;
        }
        if (Multiplayer.Client?.State != ConnectionStateEnum.ClientPlaying || TickPatch.Simulating ||
            Current.Game == null || Find.CurrentMap == null || Multiplayer.GameComp?.debugMode != true)
            return;

        if (Multiplayer.LocalServer == null)
        {
            if (beforeRejoin != null && Current.Game != beforeRejoin && Multiplayer.session?.desynced == false && Multiplayer.ShouldSync)
            {
                beforeRejoin = null;
                Ready(token, attempt, interrupted ?? "", reported.ToArray());
                return;
            }
            if (!recovering && beforeRejoin == null && phaseDone && phase == 0 && interrupted == null)
                RequestRejoin();
            if (phase == 1 && phaseDone && !recovering && !finalReadySent && Multiplayer.ShouldSync)
            {
                finalReadySent = true;
                FinalReady(token, attempt);
            }
        }

        if (Multiplayer.LocalServer != null && attempt == -1 && !requested && Multiplayer.ShouldSync && TwoPlayersReady)
        {
            requested = true;
            StartPhase(token, 0, 0, Array.Empty<string>(), Array.Empty<string>());
        }
        if (phase == 1 && phaseDone && finalReady && !recovering && TwoPlayersReady)
            Finish("completed");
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
        total = count + retained.Count;
        status = "Running scenarios";
        Touch();
    }

    internal static void CaseFinished(string name)
    {
        reported.Add(name);
        Touch();
    }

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
        if (!Active || phase < 0 || Multiplayer.LocalServer != null) return;
        interrupted = scenario;
        beforeRejoin = null;
        recovering = true;
        phaseDone = false;
        failed = true;
        status = "Saving desync diagnostics";
        previousArchives = DesyncArchives().ToHashSet();
        Touch();
        Log.Warning($"HSK_FULL {token} desync {PhaseName} {attempt} {scenario}");
    }

    private static void RequestRejoin()
    {
        var game = Current.Game;
        if (!Rejoiner.DoRejoin()) return;
        beforeRejoin = game;
        recovering = true;
        status = interrupted == null ? "Loading checkpoint" : "Reconnecting after desync";
        Touch();
    }

    [HarmonyPatch(typeof(DesyncedWindow), nameof(DesyncedWindow.WindowUpdate))]
    private static class RejoinAfterArchive
    {
        static void Postfix(bool ___infoWritten)
        {
            if (!Active || interrupted == null || beforeRejoin != null || !___infoWritten) return;
            var archives = DesyncArchives().Where(path => !previousArchives.Contains(path)).ToArray();
            Log.Message($"HSK_FULL {token} archive {PhaseName} {attempt} {(archives.Length == 0 ? "missing" : string.Join(",", archives))}");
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

    [SyncMethod(debugOnly = true)]
    private static void Ready(string launchToken, int lastAttempt, string failedCase, string[] peerReported)
    {
        if (!Multiplayer.ExecutingCmds || !Active || launchToken != token || lastAttempt != attempt ||
            Multiplayer.LocalServer == null)
            return;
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
            keep = HskQuicktestResumePlan.Retained(reported.Concat(retained), peerReported.Concat(retained), blocked);
            stalledRecoveries = keep.Length > retained.Count ? 0 : stalledRecoveries + 1;
            if (++recoveries > 16 || stalledRecoveries >= 2)
            {
                OnMainThread.Enqueue(() => Abort(token));
                return;
            }
        }
        HskDesyncSmoke.Suspend();
        recovering = true;
        int nextAttempt = attempt + 1;
        OnMainThread.Enqueue(() => StartPhase(token, nextPhase, nextAttempt, keep, blocked));
    }

    [SyncMethod(debugOnly = true)]
    private static void FinalReady(string launchToken, int lastAttempt)
    {
        if (Multiplayer.ExecutingCmds && Active && launchToken == token && lastAttempt == attempt)
            finalReady = true;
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
    private static void StartPhase(string launchToken, int nextPhase, int nextAttempt, string[] keep, string[] blocked)
    {
        if (!Multiplayer.ExecutingCmds || !Active || launchToken != token || nextAttempt != attempt + 1 ||
            nextPhase < phase || nextPhase > 1 || Multiplayer.MapContext is not { } map || TickPatch.Simulating)
            return;

        HskDesyncSmoke.Suspend();
        bool isRecovery = nextPhase == phase;
        if (!isRecovery) covered.Clear();
        phase = nextPhase;
        attempt = nextAttempt;
        retained = keep.ToHashSet();
        reported.Clear();
        reported.UnionWith(retained);
        failedCases = blocked.ToHashSet();
        failed |= blocked.Length != 0;
        phaseDone = false;
        finalReady = false;
        finalReadySent = false;
        recovering = false;
        interrupted = null;
        status = "Preparing fixtures";
        Touch();
        Log.Message(FormattableString.Invariant($"HSK_FULL {token} attempt {PhaseName} {attempt} {TickPatch.Timer}/{map.uniqueID}"));
        try
        {
            foreach (var player in Multiplayer.GameComp.playerData.Where(pair => pair.Value.godMode).OrderBy(pair => pair.Key))
                Multiplayer.GameComp.SetGodMode(player.Key, false);
            fixtures?.ClearForRepeat(map);
            fixtures = HskCommandFixtures.PrepareFull(map, fixtures, reloadedGate: nextPhase == 1);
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

    private static void CompletePhase(string result)
    {
        failed |= result == "FAIL";
        incomplete |= result == "INCOMPLETE";
        phaseDone = true;
        Touch();
    }

    private static void Touch() => lastActivity = Time.realtimeSinceStartup;

    private static void Finish(string reason)
    {
        finished = true;
        recovering = false;
        status = failed ? "FAIL" : reason == "completed" && !incomplete ? "PASS" : "INCOMPLETE";
        Log.Message($"HSK_FULL {token} summary {status} {reason}");
    }
}
