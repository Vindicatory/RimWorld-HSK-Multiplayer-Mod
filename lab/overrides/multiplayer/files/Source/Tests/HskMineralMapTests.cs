using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using NUnit.Framework;
using RimWorld.Planet;
using Verse;

namespace RimWorld.Planet
{
    internal sealed class PocketMapParent { public Map? sourceMap; }
}

namespace Minerals
{
    internal sealed class ThingDef_StaticMineral
    {
        public int LoggedTile;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public float mapSpawnProbFactor(PocketMapParent? parent, bool fail)
        {
            try
            {
                if (fail) throw new InvalidOperationException();
                return parent!.sourceMap!.Tile;
            }
            catch (Exception)
            {
                LoggedTile = parent!.sourceMap!.Tile;
                return 0;
            }
        }
    }
}

namespace Tests
{
    public class HskMineralMapTests
    {
        [Test]
        public void FailedMineralPlacementKeepsItsFallbackWithOrWithoutAPocketSource()
        {
            var harmony = new Harmony("hsk.tests.mineral-map");
            try
            {
                harmony.CreateClassProcessor(typeof(HskMineralMap)).Patch();
                var mineral = new Minerals.ThingDef_StaticMineral();
                foreach (var parent in new PocketMapParent?[] { null, new() })
                {
                    Assert.That(mineral.mapSpawnProbFactor(parent, false), Is.Zero);
                    Assert.That(mineral.LoggedTile, Is.EqualTo(-1));
                }
                var valid = new PocketMapParent { sourceMap = new Map { Tile = 43 } };
                Assert.That(mineral.mapSpawnProbFactor(valid, false), Is.EqualTo(43));
                Assert.That(mineral.mapSpawnProbFactor(valid, true), Is.Zero);
                Assert.That(mineral.LoggedTile, Is.EqualTo(43));
            }
            finally { harmony.UnpatchAll(harmony.Id); }
        }
    }
}
