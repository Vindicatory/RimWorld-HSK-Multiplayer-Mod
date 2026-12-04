using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using RimWorld;
using Verse;

namespace Multiplayer.Tests
{
    public class HskJoinAndWreckTests
    {
        private readonly Harmony harmony = new("hsk-lab.tests.wreck-salvage");

        [OneTimeSetUp]
        public void InstallPatch() => harmony.CreateClassProcessor(typeof(HskWreckSalvagePatch)).Patch();

        [OneTimeTearDown]
        public void RemovePatch() => harmony.UnpatchAll(harmony.Id);

        [TearDown]
        public void ResetClient() => Client.Multiplayer.Client = null;

        [Test]
        public void PatchesThePinnedBooleanMethodAndAllowsBothPeersToSalvageTheSameWreck()
        {
            var colony = new Faction();
            var host = new SK.DropPodLanded { Owner = colony };
            var client = new SK.DropPodLanded();
            Assert.That(client.DeconstructibleBy(colony), Is.False);

            Client.Multiplayer.Client = new object();
            Assert.That(host.DeconstructibleBy(colony), Is.True);
            Assert.That(client.DeconstructibleBy(colony), Is.True);
            Assert.That(new Building().DeconstructibleBy(colony), Is.False);
        }

        [TestCase("skyarkhangel.rimthemeslite", true)]
        [TestCase("Skyarkhangel.RimThemesLite", true)]
        [TestCase("ceteam.combatextended", false)]
        [TestCase("skyarkhangel.hsk", false)]
        [TestCase("skyarkhangel.rimthemeslite.addon", false)]
        public void OnlyExcludesTheVerifiedLocalAppearancePackage(string packageId, bool excluded)
        {
            Assert.That(HskJoinConfigPolicy.IsLocalAppearance(packageId), Is.EqualTo(excluded));
        }
    }
}

namespace RimWorld
{
    internal sealed class Faction { }

    internal sealed class BuildingProperties
    {
        public bool IsDeconstructible => true;
    }
}

namespace Verse
{
    internal sealed class ThingDef
    {
        public string defName = "UnrelatedBuilding";
        public BuildingProperties building = new();
        public bool Claimable => false;
    }

    internal class Building
    {
        public readonly ThingDef def = new();
        public Faction? Owner;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public virtual bool DeconstructibleBy(Faction faction) => ReferenceEquals(Owner, faction);
    }
}

namespace SK
{
    internal sealed class DropPodLanded : Building
    {
        public DropPodLanded() => def.defName = "ShipWreckLanded";
    }
}
