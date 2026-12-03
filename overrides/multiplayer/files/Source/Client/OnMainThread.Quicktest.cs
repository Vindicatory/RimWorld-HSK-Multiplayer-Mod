using Multiplayer.Client.Desyncs;
using Multiplayer.Common;
using Verse;

namespace Multiplayer.Client
{
    public partial class OnMainThread
    {
        private bool quickTestHostPending = GenCommandLine.CommandLineArgPassed("quicktest")
            && GenCommandLine.TryGetCommandLineArg("hsk-lab-autohost", out _);

        private void TryHostQuickTest()
        {
            QuicktestHangWatch.Pulse();
            if (!quickTestHostPending || LongEventHandler.AnyEventNowOrWaiting
                || Current.ProgramState != ProgramState.Playing || Find.CurrentMap == null)
                return;

            quickTestHostPending = false;
            if (Multiplayer.session != null || Multiplayer.LocalServer != null)
                return;

            var settings = new ServerSettings
            {
                gameName = "HSK Lab Quicktest",
                direct = true,
                directAddress = $"127.0.0.1:{MultiplayerServer.DefaultPort}",
                lan = false,
                debugMode = true,
            };
            if (HostWindow.TryStartLocalServer(settings))
                HostUtil.HostServer(settings, false);
            else
                Log.Error("HSK Lab quicktest could not start its local server.");
        }
    }
}
