using System.Runtime.CompilerServices;
using System.Reflection;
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
        public void InstallPatch()
        {
            harmony.CreateClassProcessor(typeof(HskWreckSalvagePatch)).Patch();
            foreach (var patch in typeof(HskLandedPodCargo).GetNestedTypes(BindingFlags.NonPublic))
                harmony.CreateClassProcessor(patch).Patch();
        }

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

        [TestCase(false)]
        [TestCase(true)]
        public void SpawningLandedCargoRepairsMissingContainersWithoutReplacingValidCargo(bool respawning)
        {
            var map = new Map();
            var emptyWreck = new SK.DropPodLanded();
            emptyWreck.SpawnSetup(map, respawning);
            Assert.That(emptyWreck.cargo!.innerContainer, Is.Not.Null);
            var payload = new ActiveDropPodInfo();
            var loadedPod = new SK.DropPodLanded { cargo = payload };
            loadedPod.SpawnSetup(map, respawning);
            Assert.That(loadedPod.cargo, Is.SameAs(payload));
            loadedPod.Deploy(null);
            Assert.That(loadedPod.Deployments, Is.Zero);
            loadedPod.Deploy(map);
            Assert.That(loadedPod.Deployments, Is.EqualTo(1));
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

        [Test]
        public void StocksTheExactSalvagePayloadAndPreventsItsTimedOpening()
        {
            var pod = new SK.DropPodLanded();
            pod.SpawnSetup(new Map(), false);
            var meal = new Thing();

            Assert.That(HskLandedPodCargo.StockForSalvage(pod, meal), Is.True);
            Assert.That(pod.cargo!.innerContainer.Items.Single(), Is.SameAs(meal));
            Assert.That(pod.cargo.openDelay, Is.EqualTo(int.MaxValue));
            Assert.That(HskLandedPodCargo.StockForSalvage(new Building(), meal), Is.False);
        }

        [Test]
        public void LocalQuickstartAndPublishingPreferencesDoNotCauseAJoinWarning()
        {
            var host = "<settings><HugsLib><quickstartSettings>ScenarioToGen=Crashlanded</quickstartSettings><logPublisherSettings>Host</logPublisherSettings></HugsLib><AllowTool><enabled>True</enabled></AllowTool></settings>";
            var client = "<settings><AllowTool><enabled>True</enabled></AllowTool></settings>";
            Assert.That(ComparableHugsLibSettings(host), Is.EqualTo(ComparableHugsLibSettings(client)));
        }

        [TestCase("<AllowTool><quickstartSettings>Host</quickstartSettings></AllowTool>",
            "<AllowTool><quickstartSettings>Client</quickstartSettings></AllowTool>")]
        [TestCase("<HugsLib><otherSetting>True</otherSetting></HugsLib>",
            "<HugsLib><otherSetting>False</otherSetting></HugsLib>")]
        [TestCase("<DefensivePositions><enabled>True</enabled></DefensivePositions>",
            "<DefensivePositions><enabled>False</enabled></DefensivePositions>")]
        public void SettingsOutsideTheTwoLocalHugsLibSectionsStillCauseAWarning(string host, string client)
        {
            Assert.That(ComparableHugsLibSettings($"<settings>{host}</settings>"),
                Is.Not.EqualTo(ComparableHugsLibSettings($"<settings>{client}</settings>")));
        }

        [TestCase("<settings><HugsLib>")]
        [TestCase("<!DOCTYPE settings [<!ENTITY value 'data'>]><settings>&value;</settings>")]
        [TestCase("<unknown><HugsLib><quickstartSettings>ScenarioToGen=Crashlanded</quickstartSettings></HugsLib></unknown>")]
        public void UnrecognizedOrMalformedContentsAreComparedAsProvided(string contents)
        {
            Assert.That(ComparableHugsLibSettings(contents), Is.EqualTo(contents));
        }

        [Test]
        public void TheSameXmlInAnotherModsFileIsComparedAsProvided()
        {
            const string contents = "<settings><HugsLib><quickstartSettings>ScenarioToGen=Crashlanded</quickstartSettings></HugsLib></settings>";
            Assert.That(HskJoinConfigPolicy.NormalizeForComparison("other.mod", "ModSettings", contents), Is.EqualTo(contents));
        }

        private static string ComparableHugsLibSettings(string contents) =>
            HskJoinConfigPolicy.NormalizeForComparison("unlimitedhugs.hugslib", "ModSettings", contents);
    }
}

namespace RimWorld
{
    internal sealed class Faction
    {
        public static Faction OfPlayer { get; } = new();
        public FactionIdeosTracker? ideos;
    }
    internal sealed class ActiveDropPodInfo
    {
        public readonly CargoContainer innerContainer = new();
        public int openDelay;
    }

    internal sealed class CargoContainer
    {
        public readonly List<Thing> Items = new();

        public bool TryAdd(Thing thing, bool canMergeWithExistingStacks)
        {
            if (canMergeWithExistingStacks)
                return false;
            Items.Add(thing);
            return true;
        }
    }

    internal sealed class BuildingProperties
    {
        public bool IsDeconstructible => true;
    }
}

namespace Verse
{
    internal class ThingDef
    {
        public string defName = "UnrelatedBuilding";
        public BuildingProperties building = new();
        public bool Claimable => false;
        public bool IsRangedWeapon { get; init; }
        public bool MadeFromStuff { get; init; }
        public bool IsStuff { get; init; }
        public ThingDef? blueprintDef;
    }

    internal class Building : Thing
    {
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
        public ActiveDropPodInfo? cargo;
        public int Deployments;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void SpawnSetup(Map map, bool respawningAfterLoad) { }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Deploy(Map? map)
        {
            if (map == null || cargo == null) throw new NullReferenceException();
            Deployments++;
        }
    }
}
