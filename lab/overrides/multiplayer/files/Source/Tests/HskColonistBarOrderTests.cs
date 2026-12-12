using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using NUnit.Framework;
using RimWorld;
using Verse;

namespace Multiplayer.Tests
{
    [NonParallelizable]
    internal sealed class HskColonistBarOrderTests
    {
        private readonly Harmony harmony = new("hsk.tests.portrait-order");

        [SetUp]
        public void SetUp()
        {
            harmony.CreateClassProcessor(typeof(HskColonistBarOrder)).Patch();
            Client.Multiplayer.Client = new object();
            Client.Multiplayer.InInterface = true;
        }

        [TearDown]
        public void Reset()
        {
            harmony.UnpatchAll(harmony.Id);
            Client.Multiplayer.Client = null;
            Client.Multiplayer.InInterface = false;
            Find.ColonistBar.cachedEntries.Clear();
            Find.ColonistBar.Dirty = false;
        }

        [TestCase(0, 3, 3, 1, 2)]
        [TestCase(2, 0, 2, 3, 1)]
        [TestCase(0, 2, 2, 1, 3)]
        public void DragUsesGroupLocalInsertionSlots(int from, int to, int first, int second, int third)
        {
            var map = new Map();
            var pawns = Enumerable.Range(0, 3).Select(i => new Pawn { MapHeld = map, thingIDNumber = i }).ToList();
            var other = new Pawn { MapHeld = new Map() };
            var bar = Find.ColonistBar;
            bar.cachedEntries.Add((other, 0));
            bar.cachedEntries.Add((null, 1));
            foreach (var pawn in pawns) bar.cachedEntries.Add((pawn, 1));
            bar.Reorder(from, to, 1);
            Assert.That(pawns.Select(p => p.playerSettings.displayOrder), Is.EqualTo(new[] { first, second, third }));
            Assert.That(other.playerSettings.displayOrder, Is.Zero);
            Assert.That(bar.Dirty, Is.True);
        }

        [Test]
        public void ReplayIgnoresLocalBarAndRejectsStaleGroupsAtomically()
        {
            var caravan = new object();
            var a = new Pawn { Caravan = caravan };
            var b = new Pawn { Caravan = caravan };
            HskColonistBarOrder.ApplyOrder(new() { b, a });
            Assert.That(b.playerSettings.displayOrder, Is.EqualTo(1));
            HskColonistBarOrder.ApplyOrder(new() { a, a });
            HskColonistBarOrder.ApplyOrder(new() { a, null! });
            b.Caravan = new object();
            HskColonistBarOrder.ApplyOrder(new() { a, b });
            Assert.That(a.playerSettings.displayOrder, Is.EqualTo(2));
            Assert.That(b.playerSettings.displayOrder, Is.EqualTo(1));
        }

        [Test]
        public void SoloDragUsesTheNativeHandler()
        {
            Client.Multiplayer.Client = null;
            var bar = new ColonistBar();
            bar.Reorder(0, 2, 0);
            Assert.That(bar.Native, Is.True);
        }
    }
}

namespace Multiplayer.API
{
    internal sealed class SyncMethodAttribute : Attribute { }
}

namespace RimWorld.Planet
{
    internal static class CaravanLookup
    {
        internal static object? GetCaravan(this Pawn pawn) => pawn.Caravan;
    }
}

namespace RimWorld
{
    internal sealed class Pawn_PlayerSettings
    {
        internal int displayOrder;
    }

    internal sealed class ColonistBar
    {
        internal readonly List<(Pawn? pawn, int group)> cachedEntries = new();
        internal bool Dirty;
        internal bool Native;
        internal void MarkColonistsDirty() => Dirty = true;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Reorder(int from, int to, int entryGroup) => Native = true;
    }

    internal static class MainTabWindowUtility
    {
        internal static void NotifyAllPawnTables_PawnsChanged() { }
    }
}
