using System;
using System.Linq;
using System.Text.RegularExpressions;
using Multiplayer.API;
using Multiplayer.Client.Patches;
using Multiplayer.Common;
using UnityEngine;
using Verse;

namespace Multiplayer.Client;

internal static class HskFullQuicktest
{
    private static readonly string token = ReadToken();
    private static int phase = -1;
    internal static string CoverageFile => token == null || phase < 0 ? null :
        $"HSK-CommandCoverage-{token}-{(phase == 0 ? "initial" : "rejoin")}.tsv";
    private static int requestedPhase = -1;
    private static bool phaseDone;
    private static bool failed;
    private static bool incomplete;
    private static bool rejoinRequested;
    private static bool rejoinReady;
    private static bool signalledReady;
    private static Game beforeRejoin;
    private static HskFullGameplay fixtures;
    private static float started = -1;
    private static bool finished;

    private static string ReadToken() =>
        GenCommandLine.TryGetCommandLineArg("hsk-lab-test-all", out var value) && Regex.IsMatch(value, @"^\d+-\d+-\d+$") &&
        ((GenCommandLine.TryGetCommandLineArg("hsk-lab-autohost", out var host) && host == value) ||
         (GenCommandLine.TryGetCommandLineArg("hsk-lab-autojoin", out var client) && client == value)) ? value : null;

    internal static void Update()
    {
        if (token == null || finished)
            return;
        float now = Time.realtimeSinceStartup;
        if (started < 0)
            started = now;
        if (now - started >= 600)
        {
            Finish("timeout");
            return;
        }
        if (Multiplayer.Client?.State != ConnectionStateEnum.ClientPlaying || TickPatch.Simulating ||
            Current.Game == null || Find.CurrentMap == null || Multiplayer.GameComp?.debugMode != true)
            return;

        if (Multiplayer.LocalServer == null)
        {
            if (phase == 0 && phaseDone && !rejoinRequested)
            {
                beforeRejoin = Current.Game;
                rejoinRequested = Rejoiner.DoRejoin();
            }
            else if (rejoinRequested && !signalledReady && Current.Game != beforeRejoin &&
                     Multiplayer.session?.desynced == false && Multiplayer.ShouldSync)
            {
                signalledReady = true;
                RejoinReady(token);
            }
            return;
        }

        if (!Multiplayer.ShouldSync || Multiplayer.session.desynced || Multiplayer.session.players.Count(
                player => !player.IsArbiter && player.status == PlayerStatus.Playing) != 2)
            return;

        int next = phase + 1;
        if (requestedPhase < next && (next == 0 || (phaseDone && next == 1 && rejoinReady)))
        {
            requestedPhase = next;
            StartPhase(token, next);
        }
    }

    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void StartPhase(string launchToken, int next)
    {
        if (!Multiplayer.ExecutingCmds || !Accepts(launchToken) || next != phase + 1 || next > 1 ||
            Multiplayer.MapContext is not { } map || TickPatch.Simulating)
            return;

        phase = next;
        phaseDone = false;
        Log.Message(FormattableString.Invariant($"HSK_FULL {token} {(next == 0 ? "initial" : "rejoin")} {TickPatch.Timer}/{map.uniqueID}"));
        try
        {
            foreach (var player in Multiplayer.GameComp.playerData.Where(pair => pair.Value.godMode).OrderBy(pair => pair.Key))
                Multiplayer.GameComp.SetGodMode(player.Key, false);
            fixtures?.ClearForRepeat(map);
            fixtures = HskCommandFixtures.PrepareFull(map, fixtures);
            HskDesyncSmoke.Begin(CompletePhase, fixtures);
        }
        catch (Exception exception)
        {
            Log.Error($"HSK Full Quicktest fixture setup failed: {exception}");
            failed = true;
            Finish("fixture-setup-failed");
        }
    }

    [SyncMethod(debugOnly = true)]
    private static void RejoinReady(string launchToken)
    {
        if (Multiplayer.ExecutingCmds && Accepts(launchToken))
            rejoinReady = true;
    }

    private static bool Accepts(string launchToken) => token != null && token == launchToken &&
        !finished && Multiplayer.GameComp?.debugMode == true;

    private static void CompletePhase(string result)
    {
        failed |= result == "FAIL";
        incomplete |= result == "INCOMPLETE";
        phaseDone = true;
        if (phase == 1)
            Finish("completed");
    }

    private static void Finish(string reason)
    {
        finished = true;
        string status = failed ? "FAIL" : reason == "completed" && !incomplete ? "PASS" : "INCOMPLETE";
        Log.Message($"HSK_FULL {token} summary {status} {reason}");
    }
}
