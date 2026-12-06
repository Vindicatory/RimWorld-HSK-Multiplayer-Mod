using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Tests
{
    public class HskCheckpointSafetyTests
    {
        private readonly Harmony harmony = new("hsk-lab.tests.checkpoint-safety");

        [OneTimeSetUp]
        public void Install()
        {
            harmony.CreateClassProcessor(typeof(HskBillWorkSafety)).Patch();
            harmony.CreateClassProcessor(typeof(HskCeShieldOwner)).Patch();
            harmony.CreateClassProcessor(typeof(HskMoodCacheIsolation)).Patch();
        }

        [OneTimeTearDown]
        public void Uninstall() => harmony.UnpatchAll(harmony.Id);

        [TearDown]
        public void Reset()
        {
            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = false;
            Client.Multiplayer.InInterface = false;
        }

        [Test]
        public void ALoadedBillWithoutValidStuffEndsBeforeMutatingPlacedIngredients()
        {
            Client.Multiplayer.reloading = true;
            var pawn = new Pawn();
            var material = new Thing();
            var bill = NewCraftBill();
            bill.placedThings = new() { new ThingCountClass(material, 1) };
            pawn.jobs.curJob = bill;
            var toil = Toils_Recipe.MakeUnfinishedThingIfNeeded();
            toil.actor = pawn;
            toil.initAction();

            Assert.That(pawn.jobs.Ended, Is.EqualTo(JobCondition.Incompletable));
            Assert.That(bill.placedThings![0].Count, Is.EqualTo(1));
            Assert.That(toil.Starts, Is.Zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ValidStuffAndExistingUnfinishedWorkStillUseTheOriginalToil(bool unfinishedWork)
        {
            Client.Multiplayer.Client = new object();
            var pawn = new Pawn();
            var bill = NewCraftBill();
            if (unfinishedWork)
                bill.targetB = new LocalTargetInfo(new UnfinishedThing());
            else
                bill.placedThings = new() { new ThingCountClass(new Thing { def = new ThingDef { IsStuff = true } }, 1) };
            pawn.jobs.curJob = bill;
            var toil = Toils_Recipe.MakeUnfinishedThingIfNeeded();
            toil.actor = pawn;
            toil.initAction();

            Assert.That(toil.Starts, Is.EqualTo(1));
            Assert.That(pawn.jobs.Ended, Is.Null);
        }

        [Test]
        public void OnlyAShieldWithAWearerRunsTheCeDamagePath()
        {
            var shield = new CompShield();
            Assert.That(CombatExtended.HarmonyCE.CompShield_PatchCheckPreAbsorbDamage.Prefix(out bool ground, 10, shield), Is.True);
            Assert.That(ground, Is.False);
            Assert.That(shield.Energy, Is.EqualTo(30));

            shield.Wearer = new Pawn();
            Assert.That(CombatExtended.HarmonyCE.CompShield_PatchCheckPreAbsorbDamage.Prefix(out bool worn, 10, shield), Is.False);
            Assert.That(worn, Is.True);
            Assert.That(shield.Energy, Is.EqualTo(20));
        }

        [Test]
        public void OnlySimulationCanWarmTheSameTickMoodCache()
        {
            Client.Multiplayer.Client = new object();
            var host = new Need_Mood { CurrentMood = 0.49f };
            var client = new Need_Mood();
            Client.Multiplayer.InInterface = true;
            Assert.That(host.CurInstantLevel, Is.EqualTo(0.49f));

            Client.Multiplayer.InInterface = false;
            host.CurrentMood = client.CurrentMood = 0.52f;
            Assert.That(host.CurInstantLevel, Is.EqualTo(client.CurInstantLevel).And.EqualTo(0.52f));
            host.CurrentMood = 0.45f;
            Assert.That(host.CurInstantLevel, Is.EqualTo(0.52f));
        }

        private static Job NewCraftBill() => new(12, default)
        {
            RecipeDef = new RecipeDef { unfinishedThingDef = new ThingDef { MadeFromStuff = true } },
        };
    }
}

namespace CombatExtended.HarmonyCE
{
    internal static class CompShield_PatchCheckPreAbsorbDamage
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool Prefix(out bool absorbed, int damage, CompShield shield)
        {
            absorbed = true;
            shield.Energy -= damage;
            return false;
        }
    }
}

namespace RimWorld
{
    internal class CompShield
    {
        public Pawn? Wearer;
        public int Energy = 30;
        protected Pawn? PawnOwner => Wearer;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Break()
        {
            Rand.Next();
            Energy = 0;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void AbsorbedDamage() => Rand.Next();
    }

    internal sealed class Need_Mood
    {
        private int lastInstantMoodCheckTick;
        private float lastInstantMood;
        public float CurrentMood { get; set; }

        public float CurInstantLevel
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            get
            {
                const int tick = 120;
                if (lastInstantMoodCheckTick != tick)
                {
                    lastInstantMood = CurrentMood;
                    lastInstantMoodCheckTick = tick;
                }
                return lastInstantMood;
            }
        }
    }
}

namespace Verse
{
    internal sealed class RecipeDef
    {
        public ThingDef? unfinishedThingDef;
        public bool productHasIngredientStuff;
    }

    internal sealed class ThingCountClass(Thing material, int count)
    {
        public readonly Thing thing = material;
        public int Count = count;
    }

    internal sealed class UnfinishedThing : Thing { }
}

namespace Verse.AI
{
    internal enum JobCondition { Incompletable }
    internal enum TargetIndex { A = 1, B }

    internal sealed class Toil
    {
        public Pawn? actor;
        public Action initAction = null!;
        public Action tickAction = null!;
        public int Starts;
    }

    internal static class Toils_Recipe
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Toil MakeUnfinishedThingIfNeeded()
        {
            var toil = new Toil();
            toil.initAction = () => toil.Starts++;
            return toil;
        }
    }
}
