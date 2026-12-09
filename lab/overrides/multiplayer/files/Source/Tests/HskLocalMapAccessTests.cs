using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client;
using Multiplayer.Client.Patches;
using Verse;

namespace Multiplayer.Tests
{
    public class HskLocalMapAccessTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void MapPreviewSettingsAreEffectiveOnlyOutsideNetworkPlay(bool setting)
        {
            var harmony = new Harmony("hsk.tests.map-preview");
            var client = Client.Multiplayer.Client;
            try
            {
                harmony.CreateClassProcessor(typeof(HskLocalMapAccess.PreviewControls)).Patch();
                var settings = new MapPreview.MapPreviewSettings(setting);
                Client.Multiplayer.Client = new object();
                Assert.That(settings.PreviewEnabledNow || settings.ToolbarEnabledNow, Is.False);
                Client.Multiplayer.Client = null;
                Assert.That(settings.PreviewEnabledNow, Is.EqualTo(setting));
                Assert.That(settings.ToolbarEnabledNow, Is.EqualTo(setting));
            }
            finally { Client.Multiplayer.Client = client; harmony.UnpatchAll(harmony.Id); }
        }

        [Test]
        public void WorldViewSuppressesOnlyTheMapDependentHopperReport()
        {
            var harmony = new Harmony("hsk.tests.hopper");
            var client = Client.Multiplayer.Client;
            var map = Find.CurrentMap;
            try
            {
                harmony.CreateClassProcessor(typeof(HskLocalMapAccess.HopperAlert)).Patch();
                var alert = new SK.Alert_MFNeedsHopper();
                Client.Multiplayer.Client = new object();
                Find.CurrentMap = null;
                Assert.That(alert.GetReport().Active, Is.False);
                Find.CurrentMap = new Map();
                Assert.That(alert.GetReport().Active, Is.True);
            }
            finally { Client.Multiplayer.Client = client; Find.CurrentMap = map; harmony.UnpatchAll(harmony.Id); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MissingClockPreservesTheLoadTimeResult(bool original)
        {
            bool paused = original;
            HskLocalMapAccess.ApplyPause(null!, null, ref paused);
            Assert.That(paused, Is.EqualTo(original));
            var clock = new AsyncTimeComp();
            HskLocalMapAccess.ApplyPause(clock, null, ref paused);
            Assert.That(paused, Is.True);
            HskLocalMapAccess.ApplyPause(clock, TimeSpeed.Normal, ref paused);
            Assert.That(paused, Is.False);
        }

        [Test]
        public void FactionReturnRequiresBothAcknowledgementsBeforeTheNextCommand()
        {
            var returning = new HskFactionReturn(15);
            int sends = 0;
            bool Ready(int assigned, int local) => returning.Ready(assigned, local, 38, () => sends++);
            Assert.That(Ready(15, 15) || Ready(15, 38) || Ready(38, 15), Is.False);
            Assert.That(sends, Is.Zero);
            Assert.That(Ready(38, 38) || Ready(38, 38) || Ready(15, 38), Is.False);
            Assert.That(sends, Is.EqualTo(1));
            Assert.That(Ready(15, 15), Is.True);
        }
    }
}

namespace MapPreview
{
    internal sealed class MapPreviewSettings(bool setting)
    {
        public bool PreviewEnabledNow { [MethodImpl(MethodImplOptions.NoInlining)] get => setting; }
        public bool ToolbarEnabledNow { [MethodImpl(MethodImplOptions.NoInlining)] get => setting; }
    }
}
namespace RimWorld
{
    internal readonly record struct AlertReport(bool Active)
    {
        public static AlertReport Inactive => new(false);
    }
}
namespace SK
{
    internal sealed class Alert_MFNeedsHopper
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public RimWorld.AlertReport GetReport()
        {
            if (Find.CurrentMap == null) throw new NullReferenceException();
            return new(true);
        }
    }
}
namespace Verse { internal enum TimeSpeed { Paused, Normal } }
namespace Multiplayer.Client
{
    internal sealed class AsyncTimeComp
    {
        public TimeSpeed DesiredTimeSpeed => TimeSpeed.Paused;
        public float ActualRateMultiplier(TimeSpeed speed) => speed == TimeSpeed.Paused ? 0f : 1f;
    }
}
