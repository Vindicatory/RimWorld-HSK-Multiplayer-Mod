using System.Runtime.CompilerServices;
using CombatExtended;
using HarmonyLib;
using Multiplayer.Client.Patches;
using NUnit.Framework;
using RimWorld;
using Verse;

namespace Multiplayer.Tests
{
    [NonParallelizable]
    internal sealed class HskHaulingAndMeleeTests
    {
        private readonly Harmony harmony = new("hsk.tests.hauling-and-melee");

        [TearDown]
        public void Reset()
        {
            harmony.UnpatchAll(harmony.Id);
            Client.Multiplayer.Client = null;
            Client.Multiplayer.InInterface = false;
        }

        [Test]
        public void HaulScannersUseLiveEligibleItemsInIdOrderDespiteDifferentCachedLists()
        {
            harmony.CreateClassProcessor(typeof(HskHaulCandidates.Candidates)).Patch();
            harmony.CreateClassProcessor(typeof(HskHaulCandidates.Skip)).Patch();
            Client.Multiplayer.Client = new object();
            var giver = new WorkGiver_Haul();
            var map = new Map();
            var pawn = new Pawn { Map = map };
            var first = new Thing { thingIDNumber = 10, Map = map };
            var second = new Thing { thingIDNumber = 20, Map = map };
            var despawned = new Thing { thingIDNumber = 5 };
            var notEligible = new Thing { thingIDNumber = 6, Map = map };
            map.listerThings.Items.AddRange(new[] { second, notEligible, despawned, first });
            map.listerHaulables.Forbidden.Add(notEligible);

            Assert.That(giver.ShouldSkip(pawn), Is.False);
            Assert.That(giver.PotentialWorkThingsGlobal(pawn), Is.EqualTo(new[] { first, second }));
            map.listerThings.Items.Reverse();
            map.listerHaulables.Cached.Add(second);
            Assert.That(giver.PotentialWorkThingsGlobal(pawn), Is.EqualTo(new[] { first, second }));

            Client.Multiplayer.InInterface = true;
            Assert.That(giver.PotentialWorkThingsGlobal(pawn), Is.EqualTo(new[] { second }));
            Client.Multiplayer.Client = null;
            Assert.That(giver.PotentialWorkThingsGlobal(pawn), Is.EqualTo(new[] { second }));
        }

        [Test]
        public void AutomaticMeleeTargetingStartsFreshAndPreservesManualPreferences()
        {
            harmony.CreateClassProcessor(typeof(HskCeMeleeTargeting.Damage)).Patch();
            harmony.CreateClassProcessor(typeof(HskCeMeleeTargeting.HeightQuery)).Patch();
            Client.Multiplayer.Client = new object();
            var remembered = new object();
            var neck = new object();
            var attacker = new Pawn { Faction = Faction.OfPlayer };
            var victim = new Pawn();
            var gizmo = new CompMeleeTargettingGizmo { targetBodyPart = remembered, AutomaticPart = neck };
            var verb = new Verb_MeleeAttackCE(attacker, gizmo);

            gizmo.finalHeight(victim);
            Assert.That(gizmo.targetBodyPart, Is.SameAs(remembered));
            Assert.That(verb.ApplyMeleeDamageToTarget(victim), Is.SameAs(neck));
            Assert.That(gizmo.targetBodyPart, Is.SameAs(remembered));

            gizmo.AutomaticPart = null;
            Assert.That(verb.ApplyMeleeDamageToTarget(victim), Is.Null);
            Assert.That(gizmo.targetBodyPart, Is.SameAs(remembered));
            gizmo.heightInt = 3;
            Assert.That(verb.ApplyMeleeDamageToTarget(victim), Is.SameAs(remembered));

            gizmo.ThrowAfterWrite = true;
            gizmo.heightInt = 0;
            gizmo.AutomaticPart = neck;
            Assert.Throws<InvalidOperationException>(() => verb.ApplyMeleeDamageToTarget(victim));
            Assert.That(gizmo.targetBodyPart, Is.SameAs(remembered));
        }
    }
}

namespace RimWorld
{
    internal sealed class WorkGiver_Haul
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn) => pawn.Map!.listerHaulables.Cached;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public bool ShouldSkip(Pawn pawn, bool forced = false) => pawn.Map!.listerHaulables.Cached.Count == 0;
    }

    internal sealed class ListerHaulables(Map owner)
    {
        public readonly Map map = owner;
        public readonly List<Thing> Cached = [];
        public readonly HashSet<Thing> Forbidden = [];
        [MethodImpl(MethodImplOptions.NoInlining)]
        public List<Thing> ThingsPotentiallyNeedingHauling() => Cached;
        private bool ShouldBeHaulable(Thing thing) => !Forbidden.Contains(thing);
    }
}

namespace Verse
{
    internal enum ThingRequestGroup { HaulableEver, HaulableAlways }
    internal record struct ThingRequest(ThingRequestGroup group);

    internal sealed class ListerThings
    {
        public readonly List<Thing> Items = [];
        public List<Thing> ThingsMatching(ThingRequest request) => Items;
        public List<Thing> ThingsInGroup(ThingRequestGroup group) => Items;
    }
}

namespace CombatExtended
{
    internal sealed class CompMeleeTargettingGizmo
    {
        public int heightInt;
        public object? targetBodyPart;
        public object? AutomaticPart;
        public bool ThrowAfterWrite;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public int finalHeight(Pawn pawn)
        {
            if (heightInt == 0 && AutomaticPart != null)
                targetBodyPart = AutomaticPart;
            if (ThrowAfterWrite)
                throw new InvalidOperationException();
            return heightInt;
        }
    }

    internal sealed class Verb_MeleeAttackCE : Verb
    {
        public CompMeleeTargettingGizmo CompMeleeTargettingGizmo { get; }

        public Verb_MeleeAttackCE(Pawn caster, CompMeleeTargettingGizmo gizmo)
        {
            Caster = caster;
            CompMeleeTargettingGizmo = gizmo;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public object? ApplyMeleeDamageToTarget(Pawn target)
        {
            CompMeleeTargettingGizmo.finalHeight(target);
            return CompMeleeTargettingGizmo.targetBodyPart;
        }
    }
}
