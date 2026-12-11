using System.Runtime.CompilerServices;
using AllowTool;
using HarmonyLib;
using Multiplayer.Client.Patches;
using NUnit.Framework;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Tests
{
    [NonParallelizable]
    internal sealed class HskPawnActionsTests
    {
        private readonly Harmony harmony = new("hsk.tests.pawn-actions");

        [TearDown]
        public void Reset()
        {
            harmony.UnpatchAll(harmony.Id);
            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = false;
            Scribe.mode = LoadSaveMode.Inactive;
            Scribe.loader.curXmlParent = null;
            Scribe_References.SavedVerb = null;
            Scribe_References.RegisteredVerb = false;
        }

        [Test]
        public void FinishOffOrdersCarryNoVerbAndStrikeAfterLoadingWithCurrentEquipment()
        {
            harmony.CreateClassProcessor(typeof(HskFinishOff.JobCreation)).Patch();
            harmony.CreateClassProcessor(typeof(HskFinishOff.JobSave)).Patch();
            harmony.CreateClassProcessor(typeof(HskFinishOff.Strike)).Patch();
            Client.Multiplayer.Client = new object();

            var actor = new Pawn();
            var victim = new Pawn();
            var oldVerb = new Verb { LoadId = "old" };
            actor.meleeVerbs.Entries.Add(new(oldVerb, 1));
            var job = new WorkGiver_FinishOff().JobOnThing(actor, victim, true)!;
            Assert.That(job, Is.Not.Null);
            Assert.That(job.verbToUse, Is.Null);
            Assert.That(actor.meleeVerbs.Rolls, Is.Zero);

            job.verbToUse = oldVerb;
            Scribe.mode = LoadSaveMode.Saving;
            job.ExposeData();
            Assert.That(Scribe_References.SavedVerb, Is.Null);
            Assert.That(job.verbToUse, Is.SameAs(oldVerb));

            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = true;
            Scribe_References.SavedVerb = "legacy unresolved melee verb ID";
            var xml = new System.Xml.XmlDocument();
            xml.LoadXml("<job><def>FinishOffPawn</def><verbToUse>legacy unresolved melee verb ID</verbToUse></job>");
            Scribe.loader.curXmlParent = xml.DocumentElement;
            job.def = null;
            Scribe.mode = LoadSaveMode.LoadingVars;
            job.ExposeData();
            Scribe.mode = LoadSaveMode.ResolvingCrossRefs;
            job.ExposeData();
            Assert.That(job.verbToUse, Is.Null);
            Assert.That(Scribe_References.RegisteredVerb, Is.False);

            var newVerb = new Verb { LoadId = "new" };
            actor.meleeVerbs.Entries.Clear();
            actor.meleeVerbs.Entries.Add(new(new Verb { LoadId = "weaker" }, 0.5f));
            actor.meleeVerbs.Entries.Add(new(newVerb, 2f));
            actor.meleeVerbs.Entries.Add(new(new Verb { LoadId = "zzz" }, 2f));
            var driver = new JobDriver_FinishOff(actor, job);
            driver.MakeNewToils()();
            Assert.That(driver.Strike, Is.SameAs(newVerb));
            Assert.That(job.verbToUse, Is.Null);
            Assert.That(actor.meleeVerbs.Rolls, Is.Zero);
        }

        [Test]
        public void SinglePlayerFinishOffAndOtherMultiplayerJobsKeepTheirVerbs()
        {
            harmony.CreateClassProcessor(typeof(HskFinishOff.JobCreation)).Patch();
            harmony.CreateClassProcessor(typeof(HskFinishOff.JobSave)).Patch();
            var actor = new Pawn();
            var job = new WorkGiver_FinishOff().JobOnThing(actor, new Pawn(), true)!;
            Assert.That(actor.meleeVerbs.Rolls, Is.EqualTo(1));
            Assert.That(job.verbToUse, Is.Not.Null);

            Scribe.mode = LoadSaveMode.Saving;
            job.ExposeData();
            Assert.That(Scribe_References.SavedVerb, Is.SameAs(job.verbToUse));
            Client.Multiplayer.Client = new object();
            job.def = new JobDef { defName = "AttackMelee" };
            job.ExposeData();
            Assert.That(Scribe_References.SavedVerb, Is.SameAs(job.verbToUse));
        }

        [Test]
        public void BedEligibilityIgnoresPeerRngAndRestoresItEvenIfTheQueryThrows()
        {
            harmony.CreateClassProcessor(typeof(HskBedWillingness)).Patch();
            Client.Multiplayer.Client = new object();
            var first = new Pawn { thingIDNumber = 234 };
            var second = new Pawn { thingIDNumber = 456 };
            Rand.State = 900;
            BedUtility.WillingToShareBed(first, second);
            var roll = BedUtility.Roll;
            Assert.That(Rand.State, Is.EqualTo(900));

            Rand.State = 1200;
            BedUtility.WillingToShareBed(second, first);
            Assert.That(BedUtility.Roll, Is.EqualTo(roll));
            Assert.That(BedUtility.First, Is.SameAs(first));
            Assert.That(Rand.State, Is.EqualTo(1200));

            second.thingIDNumber = -1;
            Assert.Throws<InvalidOperationException>(() => BedUtility.WillingToShareBed(first, second));
            Assert.That(Rand.State, Is.EqualTo(1200));
            Client.Multiplayer.Client = null;
            second.thingIDNumber = 456;
            BedUtility.WillingToShareBed(first, second);
            Assert.That(Rand.State, Is.EqualTo(1201));
        }

        [Test]
        public void BedEligibilityUsesCurrentRulesAfterRemovingFishCacheHooks()
        {
            var target = AccessTools.DeclaredMethod(typeof(CompAssignableToPawn_Bed), nameof(CompAssignableToPawn_Bed.IdeoligionForbids));
            var cache = typeof(PerformanceFish.ThingCompCaching.CompAssignableToPawn_Bed_Patch);
            harmony.Patch(target, new HarmonyMethod(cache, "Prefix"), new HarmonyMethod(cache, "Postfix"));
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(CompAssignableToPawn_Bed), "OtherPostfix"));
            var bed = new CompAssignableToPawn_Bed();
            var pawn = new Pawn();
            Assert.That(bed.IdeoligionForbids(pawn), Is.True);

            Assert.That(HskFishBedCache.Remove(harmony), Is.EqualTo(2));
            Assert.That(bed.IdeoligionForbids(pawn), Is.False);
            Assert.That(bed.PostfixCalls, Is.EqualTo(2));
            Assert.That(HskFishBedCache.Remove(harmony), Is.Zero);
        }

        [Test]
        public void DegradationCanJamRangedFireButCannotJamAWeaponUsedForAMeleeStrike()
        {
            harmony.CreateClassProcessor(typeof(HskDegradationMeleeJam)).Patch();
            Client.Multiplayer.Client = new object();
            Rand.State = 20;
            var melee = new Verb { IsMeleeAttack = true };
            Assert.That(Degradation.Harmony.Harmony.TryCastShot_PreFix(melee), Is.True);
            Assert.That(Rand.State, Is.EqualTo(20));
            Assert.That(Degradation.Harmony.Harmony.TryCastShot_PreFix(new Verb()), Is.False);
            Assert.That(Rand.State, Is.EqualTo(21));
            Client.Multiplayer.Client = null;
            Assert.That(Degradation.Harmony.Harmony.TryCastShot_PreFix(melee), Is.False);
            Assert.That(Rand.State, Is.EqualTo(22));
        }
    }
}

namespace AllowTool
{
    internal sealed class WorkGiver_FinishOff
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public Job? JobOnThing(Pawn pawn, Thing target, bool forced)
        {
            var verb = pawn.meleeVerbs.TryGetMeleeVerb(target);
            return verb == null ? null : new Job(1, new LocalTargetInfo(target))
            {
                def = new JobDef { defName = "FinishOffPawn" },
                verbToUse = verb
            };
        }
    }

    internal sealed class JobDriver_FinishOff(Pawn worker, Job order) : JobDriver(worker, () => { })
    {
        internal Verb? Strike;
        private int executions;

        public Action MakeNewToils()
        {
            job = order;
            var target = job.targetA.Thing;
            return () =>
            {
                if (target != null && job.verbToUse is { } verb)
                {
                    Strike = verb;
                    executions++;
                }
            };
        }
    }
}

namespace RimWorld
{
    internal sealed class CompAssignableToPawn_Bed
    {
        internal int PostfixCalls;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public bool IdeoligionForbids(Pawn pawn) => false;

        private static void OtherPostfix(CompAssignableToPawn_Bed __instance) => __instance.PostfixCalls++;
    }

    internal static class BedUtility
    {
        internal static int Roll;
        internal static Pawn? First;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool WillingToShareBed(Pawn pawn1, Pawn pawn2)
        {
            First = pawn1;
            Roll = Rand.Next();
            if (pawn1.thingIDNumber == -1) throw new InvalidOperationException();
            return true;
        }
    }
}

namespace PerformanceFish
{
    internal static class ThingCompCaching
    {
        internal static class CompAssignableToPawn_Bed_Patch
        {
            private static bool Prefix(ref bool __result)
            {
                __result = true;
                return false;
            }

            private static void Postfix() { }
        }
    }
}

namespace Degradation.Harmony
{
    internal static class Harmony
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool TryCastShot_PreFix(Verb verb)
        {
            Rand.Next();
            return false;
        }
    }
}
