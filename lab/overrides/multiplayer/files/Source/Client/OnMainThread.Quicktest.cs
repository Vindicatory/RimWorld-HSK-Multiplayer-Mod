using System;
using System.IO;
using Multiplayer.Client.Desyncs;
using Multiplayer.Common;
using UnityEngine;
using Verse;

namespace Multiplayer.Client
{
    public partial class OnMainThread
    {
        private string quickTestHostToken = GenCommandLine.CommandLineArgPassed("quicktest")
            && GenCommandLine.TryGetCommandLineArg("hsk-lab-autohost", out string hostToken) ? hostToken : null;
        private string quickTestJoinToken = GenCommandLine.TryGetCommandLineArg("hsk-lab-autojoin", out string joinToken)
            ? joinToken : null;
        private bool quickTestHostStarted;
        private float nextQuickTestJoinCheck;

        private static string QuickTestReadyPath => Path.Combine(GenFilePaths.SaveDataFolderPath, "..", QuicktestHandshake.FileName);

        private void UpdateQuickTest()
        {
            QuicktestHangWatch.Pulse();
            if (LongEventHandler.AnyEventNowOrWaiting)
                return;

            if (!string.IsNullOrEmpty(quickTestHostToken))
                TryHostQuickTest();
            if (!string.IsNullOrEmpty(quickTestJoinToken))
                TryJoinQuickTest();
            HskFullQuicktest.Update();
        }

        private void TryHostQuickTest()
        {
            if (quickTestHostStarted)
            {
                if (Multiplayer.LocalServer?.FullyStarted != true)
                    return;

                string token = quickTestHostToken;
                quickTestHostToken = null;
                try
                {
                    QuicktestHandshake.Publish(QuickTestReadyPath, token);
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    Log.Error($"HSK Lab quicktest could not publish server readiness: {exception.Message}");
                }
                return;
            }

            if (Current.ProgramState != ProgramState.Playing || Find.CurrentMap == null)
                return;

            if (Multiplayer.session != null || Multiplayer.LocalServer != null)
            {
                quickTestHostToken = null;
                return;
            }

            var settings = new ServerSettings
            {
                gameName = "HSK Lab Quicktest",
                direct = true,
                directAddress = $"127.0.0.1:{MultiplayerServer.DefaultPort}",
                lan = false,
                debugMode = true,
                autoJoinPoint = QuicktestHandshake.AutomaticJoinPoints,
            };
            if (HostWindow.TryStartLocalServer(settings))
            {
                quickTestHostStarted = true;
                HostUtil.HostServer(settings, false);
            }
            else
            {
                quickTestHostToken = null;
                Log.Error("HSK Lab quicktest could not start its local server.");
            }
        }

        private void TryJoinQuickTest()
        {
            if (Multiplayer.session != null)
            {
                quickTestJoinToken = null;
                return;
            }

            if (Current.ProgramState != ProgramState.Entry || Time.realtimeSinceStartup < nextQuickTestJoinCheck)
                return;

            nextQuickTestJoinCheck = Time.realtimeSinceStartup + 1f;
            if (!QuicktestHandshake.IsReady(QuickTestReadyPath, quickTestJoinToken))
                return;

            quickTestJoinToken = null;
            ClientUtil.TryConnectWithWindow("127.0.0.1", MultiplayerServer.DefaultPort, false);
        }
    }
}
