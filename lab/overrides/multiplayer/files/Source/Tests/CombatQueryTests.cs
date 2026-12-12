using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Tests
{
    public class CombatQueryTests
    {
        [TestCase(false, false, 1)]
        [TestCase(true, false, 0)]
        [TestCase(false, true, 0)]
        public void WaitStanceChangesUseTheScheduledAttackCheckInMultiplayer(bool connected, bool reloading, int immediateChecks)
        {
            var harmony = new Harmony("hsk.tests.wait-stance");
            try
            {
                harmony.CreateClassProcessor(typeof(HskCombatQueries.WaitStance)).Patch();
                Client.Multiplayer.Client = connected ? new object() : null;
                Client.Multiplayer.reloading = reloading;
                var job = new JobDriver_Wait();
                job.Notify_StanceChanged();
                Assert.That(job.AttackChecks, Is.EqualTo(immediateChecks));
                job.WaitTick();
                Assert.That(job.AttackChecks, Is.EqualTo(immediateChecks + 1));
            }
            finally
            {
                Client.Multiplayer.Client = null;
                Client.Multiplayer.reloading = false;
                harmony.UnpatchAll(harmony.Id);
            }
        }

        [Test]
        public void RangedAutoAttackPreservesGunsAndSkipsOnlyTheDiscardedMeleeRoll()
        {
            var harmony = new Harmony("hsk.tests.ranged-probe");
            try
            {
                harmony.CreateClassProcessor(typeof(HskCombatQueries.WaitAttack)).Patch();
                harmony.CreateClassProcessor(typeof(HskCombatQueries.MeleeFallback)).Patch();
                var pawn = new Pawn();
                Client.Multiplayer.Client = new object();
                var job = new JobDriver_Wait();
                Assert.That(job.CheckForAutoAttack(pawn), Is.Null);
                Assert.That(pawn.meleeVerbs.Rolls, Is.Zero);
                Assert.That(pawn.CurrentEffectiveVerb, Is.Not.Null);
                pawn.RangedWeapon = new Verb();
                Assert.That(job.CheckForAutoAttack(pawn), Is.SameAs(pawn.RangedWeapon));
                Assert.That(pawn.meleeVerbs.Rolls, Is.EqualTo(1));
                Client.Multiplayer.Client = null;
                pawn.RangedWeapon = null;
                Assert.That(job.CheckForAutoAttack(pawn), Is.Not.Null);
            }
            finally { Client.Multiplayer.Client = null; harmony.UnpatchAll(harmony.Id); }
        }

        [Test]
        public void SharedCasingUsesShooterCellAndRejectsRenderOnlyDrops()
        {
            var drawCell = new IntVec3(2);
            var map = new Map();
            try
            {
                Client.Multiplayer.Client = new object();
                Assert.That(HskCombatQueries.CasingFilth.Prefix(ref drawCell, map), Is.False);
                HskCombatQueries.CasingSource = new Thing { Map = map, Position = new IntVec3(7) };
                Assert.That(HskCombatQueries.CasingFilth.Prefix(ref drawCell, new Map()), Is.False);
                Assert.That(HskCombatQueries.CasingFilth.Prefix(ref drawCell, map), Is.True);
                Assert.That(drawCell.X, Is.EqualTo(7));
            }
            finally { HskCombatQueries.CasingSource = null; Client.Multiplayer.Client = null; }
        }

        [Test]
        public void CombatExtendedDefaultsAndTutorialDoNotHideSimulationChanges()
        {
            string Compare(string fields) => HskJoinConfigPolicy.NormalizeForComparison("ceteam.combatextended", "Controller",
                "<SettingsBlock><ModSettings Class='CombatExtended.Settings'><smokeEffects>False</smokeEffects>" +
                fields + "</ModSettings></SettingsBlock>");
            Assert.That(Compare("\r\n\t\t<ShowTutorialPopup>False</ShowTutorialPopup>\n\t<explosionPenMultiplier>1</explosionPenMultiplier>" +
                "\n\t<explosionFalloffFactor>1.0</explosionFalloffFactor>\n\t<medicineSearchRadius>5</medicineSearchRadius>\n"),
                Is.EqualTo(Compare("")));
            foreach (var field in new[] { "explosionPenMultiplier", "explosionFalloffFactor", "medicineSearchRadius" })
                Assert.That(Compare($"<{field}>2</{field}>"), Is.Not.EqualTo(Compare("")));
        }

        [Test]
        public void MapPreviewOnlyLayoutIsEquivalentToMissingSettings()
        {
            const string header = "<SettingsBlock><ModSettings Class='MapPreview.MapPreviewSettings'>";
            const string end = "</ModSettings></SettingsBlock>";
            const string local = "<PreviewWindowSize>250</PreviewWindowSize><PreviewWindowPos>(978,105)</PreviewWindowPos><ToolbarWindowPos>(978,50)</ToolbarWindowPos>";
            string Compare(string contents) => HskJoinConfigPolicy.NormalizeForComparison("m00nl1ght.mappreview", "MapPreviewMod", header + contents + end);
            Assert.That(Compare(local), Is.Null);
            Assert.That(Compare("\r\n\t" + local + "\r\n"), Is.Null);
            Assert.That(HskJoinConfigPolicy.NormalizeForComparison("m00nl1ght.mappreview", "MapPreviewMod",
                "<?xml version=\"1.0\"?>\r\n" + (header + local + end).Replace("><", ">\r\n\t<")), Is.Null);
            Assert.That(Compare(local + "<Generator>true</Generator>"), Is.EqualTo(Compare("<Generator>true</Generator>")));
            Assert.That(Compare("<Generator>true</Generator>"), Is.Not.EqualTo(Compare("<Generator>false</Generator>")));
        }

        [Test]
        public void AnalyzerLayoutAndEmptyPatchListsDoNotCauseAMismatch()
        {
            string Compare(string fields) => HskJoinConfigPolicy.NormalizeForComparison("dubwise.dubsperformanceanalyzer.steam",
                "Modbase", "<SettingsBlock><ModSettings Class='Analyzer.Settings'>" + fields + "</ModSettings></SettingsBlock>");
            const string local = "<showMax>True</showMax><columnSettings><li/></columnSettings><updatesPerSecond>2</updatesPerSecond>";
            Assert.That(Compare(local + "<SavedPatches_Update/><SavedPatches_Tick/><allEnabled><li>False</li></allEnabled>"), Is.Null);
            Assert.That(Compare(local + "<SavedPatches_Tick><li>custom</li></SavedPatches_Tick>"), Does.Contain("custom"));
            Assert.That(Compare(local + "<allEnabled><li>True</li></allEnabled>"), Does.Contain("<li>True</li>"));
            Assert.That(Compare(local + "\n\t<setting> </setting>"), Is.EqualTo(Compare("<setting> </setting>")));
            Assert.That(Compare("<setting> </setting>"), Is.Not.EqualTo(Compare("<setting/>")));
            Assert.That(Compare(local + "<disableThreadedPatching>True</disableThreadedPatching>"),
                Does.Contain("disableThreadedPatching"));
        }
    }
}

namespace Verse.AI
{
    internal sealed class JobDriver_Wait
    {
        internal int AttackChecks { get; private set; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Notify_StanceChanged() => WaitTick();

        public void WaitTick() => AttackChecks++;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public Verb? CheckForAutoAttack(Pawn pawn) => pawn.CurrentEffectiveVerb;
    }
}

namespace RimWorld
{
    internal sealed class Pawn_MeleeVerbs
    {
        internal int Rolls;
        internal List<VerbEntry> Entries { get; } = [];
        public List<VerbEntry> GetUpdatedAvailableVerbsList(bool terrainTools) => Entries;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public Verb TryGetMeleeVerb(Thing? target) { Rolls++; return new Verb(); }
    }

    internal readonly record struct VerbEntry(Verb verb, float Weight)
    {
        public float GetSelectionWeight(Thing target) => Weight;
    }
}
