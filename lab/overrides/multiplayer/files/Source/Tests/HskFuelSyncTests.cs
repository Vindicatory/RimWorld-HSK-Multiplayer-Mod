using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client;
using Multiplayer.Client.Patches;
using NUnit.Framework;
using Verse;

namespace Multiplayer.Tests
{
    [NonParallelizable]
    internal sealed class HskFuelSyncTests
    {
        private readonly Harmony harmony = new("hsk.tests.fuel");

        [SetUp]
        public void Prepare()
        {
            Client.Sync.methodBaseToInternalId.Clear();
            HskFuelSync.Register();
            Client.Multiplayer.Client = new object();
            Client.Multiplayer.InInterface = true;
        }

        [TearDown]
        public void Reset()
        {
            harmony.UnpatchAll(harmony.Id);
            Client.Multiplayer.Client = null;
            Client.Multiplayer.InInterface = false;
            Client.Sync.methodBaseToInternalId.Clear();
            TestFuelHandler.Watched.Clear();
            SyncFieldUtil.Depth = 0;
        }

        [Test]
        public void ViewingFuelPreservesBambooAndWatchesAllThreeControls()
        {
            harmony.CreateClassProcessor(typeof(HskFuelSync.FuelTab)).Patch();
            var tab = new SK.ITab_Fuel();
            tab.FillTab();
            Assert.That(tab.burner.filterFuelCurrent.Pruned, Is.False);
            Assert.That(TestFuelHandler.Watched.Select(x => x.Name), Is.EquivalentTo(new[]
                { "configuredTargetFuelLevel", "configuredAutoRefuelLevel", "ingredientSearchRadius" }));
            Assert.That(SyncFieldUtil.Depth, Is.Zero);
            Client.Multiplayer.Client = null;
            tab.FillTab();
            Assert.That(tab.burner.filterFuelCurrent.Pruned, Is.True);
        }

        [Test]
        public void FuelFilterUsesItsBuildingAndReleasesContextAfterExceptions()
        {
            harmony.CreateClassProcessor(typeof(HskFuelSync.FilterWindow)).Patch();
            var window = new SK.Window_ThingFilter();
            Assert.Throws<InvalidOperationException>(() => window.DoWindowContents());
            Assert.That(window.Seen!.Filter, Is.SameAs(window.burner.filterFuelCurrent));
            Assert.That(window.Seen.ParentFilter, Is.SameAs(window.burner.FuelFilter));
            Assert.That(ThingFilterMarkers.DrawnThingFilter, Is.Null);
        }

        [Test]
        public void WatchesEverySelectedBurnerAndRegistersOnlyPlayerActions()
        {
            harmony.CreateClassProcessor(typeof(HskFuelSync.GroupSlider)).Patch();
            var slider = new SK.Command_SetTargetFuelLevel();
            slider.ProcessInput()(7);
            Assert.That(TestFuelHandler.Watched.Select(x => x.Owner), Is.EqualTo(slider.refuelables));
            Assert.That(SyncFieldUtil.Depth, Is.Zero);
            var registered = Client.Sync.methodBaseToInternalId.Keys;
            Assert.That(registered.Count, Is.EqualTo(2));
            Assert.That(registered.Single(m => m.Name == "DropFuel").GetParameters(), Is.Empty);
        }
    }
}

namespace Multiplayer.API
{
    internal abstract record ThingFilterContext
    {
        public abstract ThingFilter Filter { get; }
        public abstract ThingFilter ParentFilter { get; }
    }

    internal interface ISyncField { void Watch(object owner); }
}

namespace Multiplayer.Client
{
    internal static class ThingFilterMarkers { internal static API.ThingFilterContext? DrawnThingFilter; }

    internal static class SyncFieldUtil
    {
        internal static int Depth;
        internal static void FieldWatchPrefix() => Depth++;
        internal static void FieldWatchPostfix() => Depth--;
    }

    internal sealed class TestFuelHandler(string name) : API.ISyncField
    {
        public static readonly List<(string Name, object Owner)> Watched = new();
        public void Watch(object owner) => Watched.Add((name, owner));
        public TestFuelHandler SetBufferChanges() => this;
        public void SetDebugOnly() { }
    }
}

namespace Verse
{
    internal sealed class SpecialThingFilterDef { }
    internal sealed class ThingFilter
    {
        public bool Pruned;
        public void SetDisallowAll(IEnumerable<ThingDef>? defs = null, IEnumerable<SpecialThingFilterDef>? special = null)
            => Pruned = true;
    }
}

namespace RimWorld
{
    internal class CompRefuelable : ThingComp { }
}

namespace SK
{
    internal sealed class CompFueled : RimWorld.CompRefuelable
    {
        public ThingFilter filterFuelCurrent = new();
        public ThingFilter FuelFilter { get; } = new();
        public int Level;
        public void DropFuel() => Level = 0;
        public void DropFuel(int count) => Level -= count;
        public Action CompGetGizmosExtra() => () => Level++;
    }

    internal sealed class ITab_Fuel
    {
        public CompFueled burner = new();
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void FillTab() => burner.filterFuelCurrent.SetDisallowAll();
    }

    internal sealed class Window_ThingFilter
    {
        public CompFueled burner = new();
        public Multiplayer.API.ThingFilterContext? Seen;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void DoWindowContents()
        {
            Seen = ThingFilterMarkers.DrawnThingFilter;
            throw new InvalidOperationException();
        }
    }

    internal sealed class Command_SetTargetFuelLevel
    {
        public readonly List<CompFueled> refuelables = new() { new(), new() };
        public Action<int> ProcessInput() => value => refuelables.ForEach(owner => owner.Level = value);
    }
}
