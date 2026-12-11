using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using RimWorld;
using Verse;

namespace Multiplayer.Tests
{
    public class HskPawnGenerationTests
    {
        private readonly Harmony harmony = new("hsk-lab.tests.pawn-generation");
        private readonly PawnKindDef scenario = new();
        private readonly PawnKindDef sharedRaidKind = new();
        private readonly FactionDef raidFaction = new();
        private readonly FactionDef playerFaction = new();

        [OneTimeSetUp]
        public void InstallPatches()
        {
            harmony.CreateClassProcessor(typeof(SK.GeneratePawn_DefaultXenotypeRace_Patch)).Patch();
            harmony.CreateClassProcessor(typeof(HskStarterPawnKindScope)).Patch();
            harmony.CreateClassProcessor(typeof(HskRecruitDisguiseMap)).Patch();
            harmony.CreateClassProcessor(typeof(SK.Patch_PawnGroupKindWorker_Normal_GeneratePawns)).Patch();
            harmony.CreateClassProcessor(typeof(HskRaidPawnCapMap)).Patch();
        }

        [OneTimeTearDown]
        public void RemovePatches() => harmony.UnpatchAll(harmony.Id);

        [SetUp]
        public void Reset()
        {
            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = false;
            ModLister.BiotechInstalled = true;
            Rand.State = 100;
            Find.CurrentMap = new Map();
            Find.Maps.Clear();
            DefDatabase<PawnKindDef>.AllDefsListForReading.Clear();
            DefDatabase<PawnKindDef>.AllDefsListForReading.Add(sharedRaidKind);
            sharedRaidKind.defaultFactionType = raidFaction;
            sharedRaidKind.techHediffsChance = 0;
            sharedRaidKind.techHediffsMoney = new FloatRange(0);
            sharedRaidKind.apparelRequired = new List<ThingDef>();
            sharedRaidKind.weaponTags = null;
            scenario.weaponTags = new List<string> { "StarterWeapon" };
            scenario.techHediffsChance = 1;
            scenario.techHediffsMoney = new FloatRange(20);
        }

        private PawnGenerationRequest Starter(bool fail = false) =>
            new(scenario, sharedRaidKind, playerFaction, PawnGenerationContext.PlayerStarter, new XenotypeDef(), fail);

        private PawnGenerationRequest Raid() =>
            new(sharedRaidKind, sharedRaidKind, raidFaction, PawnGenerationContext.NonPlayer, null, false);

        [Test]
        public void StarterUsesScenarioOverridesWithoutChangingLaterRaidOrRecruitInputs()
        {
            var originalApparel = sharedRaidKind.apparelRequired;
            var starter = PawnGenerator.GeneratePawn(Starter());
            Assert.That(starter.Kind, Is.SameAs(sharedRaidKind));
            Assert.That(starter.Faction, Is.SameAs(playerFaction));
            Assert.That(starter.HasImplant, Is.True);
            Assert.That(starter.WeaponTags, Is.SameAs(scenario.weaponTags));

            int next = Rand.State + 1;
            var raid = PawnGenerator.GeneratePawn(Raid());
            Assert.That(raid.Faction, Is.SameAs(raidFaction));
            Assert.That(raid.HasImplant, Is.False);
            Assert.That(raid.WeaponTags, Is.Null);
            Assert.That(Rand.Next(), Is.EqualTo(next));
            Assert.That(sharedRaidKind.apparelRequired, Is.SameAs(originalApparel));
            Assert.That(DefDatabase<PawnKindDef>.AllDefsListForReading.Single(kind => kind.defaultFactionType == raidFaction),
                Is.SameAs(sharedRaidKind));
        }

        [Test]
        public void FailedStarterRestoresDefaultsAndPreservesTheException()
        {
            Assert.Throws<InvalidOperationException>(() => PawnGenerator.GeneratePawn(Starter(fail: true)));
            Assert.That(sharedRaidKind.defaultFactionType, Is.SameAs(raidFaction));
            Assert.That(sharedRaidKind.techHediffsMoney, Is.EqualTo(new FloatRange(0)));
            Assert.That(sharedRaidKind.techHediffsChance, Is.Zero);
            Assert.That(sharedRaidKind.weaponTags, Is.Null);
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public void RecruitDisguiseUsesPawnMapOnBothPeersAndDuringReload(bool connected, bool reloading)
        {
            Client.Multiplayer.Client = connected ? new object() : null;
            Client.Multiplayer.reloading = reloading;
            var map = new Map();
            var pawn = new Pawn { Map = map };

            Assert.That(SK.Events.IncidentWorker_WandererJoinTraitor.SetDisguisedName(pawn), Is.SameAs(map));
            Find.CurrentMap = new Map();
            Assert.That(SK.Events.IncidentWorker_WandererJoinTraitor.SetDisguisedName(pawn), Is.SameAs(map));
            Assert.That(Rand.State, Is.EqualTo(102));
        }

        [Test]
        public void RecruitDisguiseWithoutASpawnMapSkipsTheDrawInMultiplayer()
        {
            Client.Multiplayer.Client = new object();
            Assert.That(SK.Events.IncidentWorker_WandererJoinTraitor.SetDisguisedName(new Pawn()), Is.Null);
            Assert.That(Rand.State, Is.EqualTo(100));
        }

        [Test]
        public void RecruitDisguiseInSinglePlayerRetainsTheOriginalMapLookup()
        {
            var pawn = new Pawn { Map = new Map() };
            Assert.That(SK.Events.IncidentWorker_WandererJoinTraitor.SetDisguisedName(pawn), Is.SameAs(Find.CurrentMap));
            Assert.That(Rand.State, Is.EqualTo(101));
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public void RaidCapUsesExistingHostilesOnTheDestinationMap(bool connected, bool reloading)
        {
            Client.Multiplayer.Client = connected ? new object() : null;
            Client.Multiplayer.reloading = reloading;
            var target = new Map { Tile = 42 };
            target.mapPawns.Pawns.AddRange(new[] { new Pawn { Hostile = true }, new Pawn { Hostile = true }, new Pawn() });
            Find.Maps.Add(target);

            Assert.That(GenerateRaid(42), Is.EqualTo(8));
            Find.CurrentMap.mapPawns.Pawns.Add(new Pawn { Hostile = true });
            Assert.That(GenerateRaid(42), Is.EqualTo(8));
        }

        [Test]
        public void RaidWithoutALoadedTargetOnlyUsesTheBaseCap()
        {
            Client.Multiplayer.Client = new object();
            Find.CurrentMap!.mapPawns.Pawns.Add(new Pawn { Hostile = true });
            Assert.That(GenerateRaid(42), Is.EqualTo(10));
        }

        [Test]
        public void RaidCapInSinglePlayerRetainsTheViewedMap()
        {
            Find.CurrentMap!.mapPawns.Pawns.Add(new Pawn { Hostile = true });
            Assert.That(GenerateRaid(42), Is.EqualTo(9));
        }

        private static int GenerateRaid(int tile)
        {
            var roster = new List<Pawn>();
            new PawnGroupKindWorker_Normal().GeneratePawns(new PawnGroupMakerParms { tile = tile },
                new PawnGroupMaker(), roster, true);
            return roster.Count;
        }
    }
}

namespace SK
{
    [HarmonyPatch(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn))]
    internal static class GeneratePawn_DefaultXenotypeRace_Patch
    {
        [HarmonyPriority(Priority.Last)]
        static void Prefix(ref PawnGenerationRequest request)
        {
            if (request.ForcedXenotype == null || request.Context != PawnGenerationContext.PlayerStarter)
                return;

            var scenario = request.KindDef;
            var kind = request.Replacement;
            kind.defaultFactionType = request.Faction;
            kind.weaponTags = scenario.weaponTags;
            kind.techHediffsChance = scenario.techHediffsChance;
            kind.techHediffsMoney = scenario.techHediffsMoney;
            kind.apparelRequired = new List<ThingDef>();
            request = request with { KindDef = kind };
        }
    }

    [HarmonyPatch(typeof(PawnGroupKindWorker_Normal), nameof(PawnGroupKindWorker_Normal.GeneratePawns))]
    internal static class Patch_PawnGroupKindWorker_Normal_GeneratePawns
    {
        static void Postfix(PawnGroupKindWorker_Normal __instance, PawnGroupMakerParms parms, PawnGroupMaker groupMaker,
            List<Pawn> outPawns, bool errorOnZeroResults)
        {
            const int cap = 10;
            if (outPawns.Count <= cap)
                return;

            outPawns.RemoveRange(cap, outPawns.Count - cap);
            int existing = Find.CurrentMap!.mapPawns.AllPawnsSpawned.Count(pawn => pawn.Hostile);
            int reduction = Math.Min(existing, cap - 1);
            outPawns.RemoveRange(cap - reduction, reduction);
        }
    }
}

namespace SK.Events
{
    internal static class IncidentWorker_WandererJoinTraitor
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Map? SetDisguisedName(Pawn pawn)
        {
            var map = Find.CurrentMap;
            Rand.Next();
            return map;
        }
    }
}

namespace RimWorld
{
    internal sealed class FactionDef { }
    internal sealed class XenotypeDef { }
    internal sealed class PawnGroupMaker { }
    internal sealed class PawnGroupMakerParms
    {
        public int tile = -1;
    }

    internal sealed class PawnGroupKindWorker_Normal
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void GeneratePawns(PawnGroupMakerParms parms, PawnGroupMaker groupMaker, List<Pawn> outPawns, bool errorOnZeroResults)
        {
            for (int i = 0; i < 12; i++)
                outPawns.Add(new Pawn());
        }
    }

    internal enum PawnGenerationContext
    {
        All,
        PlayerStarter,
        NonPlayer,
    }

    internal static class PawnGenerationContextUtility
    {
        public static bool Includes(this PawnGenerationContext context, PawnGenerationContext expected) =>
            context == PawnGenerationContext.All || context == expected;
    }
}

namespace Verse
{
    internal readonly record struct FloatRange(int Value);
    internal sealed class ThingStyleDef { }

    internal class PawnKindDef
    {
        public FactionDef? defaultFactionType;
        public FloatRange apparelMoney;
        public List<string>? apparelTags;
        public List<ThingDef>? apparelRequired;
        public FloatRange weaponMoney;
        public List<string>? weaponTags;
        public ThingStyleDef? weaponStyleDef;
        public FloatRange techHediffsMoney;
        public List<string>? techHediffsTags;
        public float techHediffsChance;
        public List<ThingDef>? techHediffsRequired;
    }

    internal static class DefDatabase<T>
    {
        public static List<T> AllDefsListForReading { get; } = new();
        public static T? GetNamedSilentFail(string name) =>
            Enumerable.FirstOrDefault(AllDefsListForReading, item => item is DesignationDef def && def.defName == name);
    }

    internal static class ModLister
    {
        public static bool BiotechInstalled { get; set; }
    }

    internal readonly record struct PawnGenerationRequest(PawnKindDef KindDef, PawnKindDef Replacement,
        FactionDef Faction, PawnGenerationContext Context, XenotypeDef? ForcedXenotype, bool Fail);

    internal static class PawnGenerator
    {
        internal sealed record Generated(PawnKindDef Kind, FactionDef? Faction, bool HasImplant, List<string>? WeaponTags);

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static Generated GeneratePawn(PawnGenerationRequest request)
        {
            if (request.Fail)
                throw new InvalidOperationException("Fixture generation failed.");
            var kind = request.KindDef;
            bool hasImplant = kind.techHediffsChance > 0 && Rand.Next() > 0;
            return new(kind, kind.defaultFactionType, hasImplant, kind.weaponTags);
        }
    }
}
