using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using Verse;
using Verse.AI;

namespace Multiplayer.Tests
{
    public class HskCombatRecoveryTests
    {
        private readonly Harmony harmony = new("hsk-lab.tests.combat-recovery");

        [OneTimeSetUp]
        public void Install()
        {
            harmony.CreateClassProcessor(typeof(HskCeLiveInventory)).Patch();
            harmony.CreateClassProcessor(typeof(HskSeedsPlanterInputs)).Patch();
            harmony.CreateClassProcessor(typeof(HskGeneratorMapGuard)).Patch();
        }

        [OneTimeTearDown]
        public void Uninstall() => harmony.UnpatchAll(harmony.Id);

        [TearDown]
        public void Reset()
        {
            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = false;
            Client.Multiplayer.InInterface = false;
            DebugSettings.godMode = false;
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public void ReloadAndFallbackUseLiveItemsInIdOrderDespiteDifferentCaches(bool connected, bool loading)
        {
            Client.Multiplayer.Client = connected ? new object() : null;
            Client.Multiplayer.reloading = loading;
            var pawn = new Pawn();
            var stale = Weapon(4, ranged: true);
            var ranged = Weapon(7, ranged: true);
            var melee = Weapon(2, ranged: false);
            var ammo = new Thing { thingIDNumber = 6, def = new CombatExtended.AmmoDef() };
            pawn.inventory.innerContainer.AddRange(new[] { Weapon(12, ranged: true), melee, ranged, ammo });
            var inventory = new CombatExtended.CompInventory(pawn, stale);

            DebugSettings.godMode = true;
            var comp = new CombatExtended.CompAmmoUser(inventory);
            comp.TryStartReload();
            Assert.That(comp.Chosen, Is.SameAs(ranged));
            Assert.That(inventory.rangedWeaponList.Select(item => item.thingIDNumber), Is.EqualTo(new[] { 7, 12 }));
            Assert.That(inventory.ammoList, Is.EqualTo(new[] { ammo }));
            Assert.That(inventory.AmmoCountOfDef(ammo.def), Is.EqualTo(1));

            pawn.inventory.innerContainer.RemoveAll(item => item.def.IsRangedWeapon);
            Assert.That(inventory.TryFindViableWeapon(), Is.SameAs(melee));
        }

        [Test]
        public void LocalInterfaceKeepsTheOriginalCacheAndGodMode()
        {
            Client.Multiplayer.Client = new object();
            Client.Multiplayer.InInterface = true;
            var stale = Weapon(4, ranged: true);
            var inventory = new CombatExtended.CompInventory(new Pawn(), stale);
            DebugSettings.godMode = true;
            var comp = new CombatExtended.CompAmmoUser(inventory);

            comp.TryStartReload();
            Assert.That(comp.Chosen, Is.Null);
            Assert.That(inventory.TryFindViableWeapon(), Is.SameAs(stale));
        }

        [Test]
        public void ReadingAmmoDisplayDoesNotMarkASavedPickupOnOnlyOnePeer()
        {
            Client.Multiplayer.Client = new object();
            var inventory = new CombatExtended.CompInventory(new Pawn(), Weapon(1, ranged: true));
            Client.Multiplayer.InInterface = true;
            inventory.UpdateInventory();
            Assert.That(inventory.Pickup.pickedUp, Is.False);

            Client.Multiplayer.InInterface = false;
            inventory.UpdateInventory();
            Assert.That(inventory.Pickup.pickedUp, Is.True);
        }

        [Test]
        public void EmptyGunAvailabilityDoesNotReloadOrResetAimFromTheInterface()
        {
            Client.Multiplayer.Client = new object();
            var pawn = new Pawn();
            var weapon = Weapon(4, ranged: true);
            pawn.inventory.innerContainer.Add(weapon);
            var ammo = new CombatExtended.CompAmmoUser(new CombatExtended.CompInventory(pawn, weapon));
            var verb = new CombatExtended.Verb_ShootCE(ammo);

            Client.Multiplayer.InInterface = true;
            Assert.That(verb.Available(), Is.False);
            Assert.That(ammo.Chosen, Is.Null);
            Assert.That(verb.ResetCount, Is.Zero);

            Client.Multiplayer.InInterface = false;
            Assert.That(verb.Available(), Is.False);
            Assert.That(ammo.Chosen, Is.SameAs(weapon));
            Assert.That(verb.ResetCount, Is.EqualTo(1));
        }

        [TestCase(null, false)]
        [TestCase("Fungiponics", true)]
        [TestCase("Hydroponic", true)]
        public void SowingUsesNullablePlanterTagsAndThePlantSeedWhenTheJobHasNoTargetB(string? tag, bool planter)
        {
            var seed = new ThingDef();
            var worker = new SeedsPlease.WorkGiver_GrowerSowWithSeeds
            {
                PlanterTag = tag,
                Carried = new Thing { def = seed },
                Plant = new ThingDef { blueprintDef = seed },
            };
            Assert.That(worker.JobOnCell(new Pawn(), new IntVec3(), false), Is.Not.Null);
            Assert.That(worker.PlanterMatched, Is.EqualTo(planter));

            worker.Carried = new Thing();
            Assert.That(worker.JobOnCell(new Pawn(), new IntVec3(), false), Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void GeneratorSkipsMapWorkWhenComponentsLeaveItWithoutAMap(bool reactor)
        {
            ThingWithComps generator = reactor
                ? new SK.Building_AntimatterReactor { Map = new Map(), DespawnInBaseTick = true }
                : new SK.Building_XenonIonTurbine { Map = new Map(), DespawnInBaseTick = true };
            Assert.DoesNotThrow(generator.Tick);
            Assert.That(generator.ComponentTicks, Is.EqualTo(1));
        }

        [Test]
        public void GeneratorStillRunsMapWorkWhenSpawned()
        {
            var generator = new SK.Building_XenonIonTurbine { Map = new Map() };
            generator.Tick();
            Assert.That(generator.HeatTicks, Is.EqualTo(1));
        }

        private static ThingWithComps Weapon(int id, bool ranged) => new()
        {
            thingIDNumber = id,
            def = new ThingDef { IsRangedWeapon = ranged },
            Equippable = new CompEquippable(),
        };
    }
}

namespace Verse
{
    internal readonly record struct IntVec3(int X)
    {
        public int LengthHorizontalSquared => X * X;
        public static IntVec3 operator -(IntVec3 left, IntVec3 right) => new(left.X - right.X);
    }
    internal static class DebugSettings { public static bool godMode; }
}

namespace CombatExtended
{
    internal sealed class AmmoDef : ThingDef { }
    internal sealed class HoldRecord { public bool pickedUp; }

    internal sealed class CompInventory(Pawn pawn, ThingWithComps cached) : ThingComp
    {
        private readonly List<Thing> ammoListCached = new();
        private readonly List<ThingWithComps> rangedWeaponListCached = new() { cached };
        private readonly List<ThingWithComps> meleeWeaponListCached = new();

        private readonly Pawn fixtureOwner = pawn;
        internal readonly HoldRecord Pickup = new();
        public List<Thing> ammoList { [MethodImpl(MethodImplOptions.NoInlining)] get => ammoListCached; }
        public List<ThingWithComps> rangedWeaponList { [MethodImpl(MethodImplOptions.NoInlining)] get => rangedWeaponListCached; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal int AmmoCountOfDef(ThingDef def) => Enumerable.Count(ammoListCached, item => item.def == def);

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal void UpdateInventory() => Pickup.pickedUp = true;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal ThingWithComps? TryFindViableWeapon()
        {
            parent = fixtureOwner;
            return Enumerable.FirstOrDefault(rangedWeaponListCached) ?? Enumerable.FirstOrDefault(meleeWeaponListCached);
        }
    }

    internal sealed class Verb_ShootCE(CompAmmoUser? ammo) : Verb
    {
        internal int ResetCount;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal bool Available()
        {
            ammo!.TryStartReload();
            resetRetarget();
            return false;
        }

        private void resetRetarget() => ResetCount++;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public bool OnCastSuccessful() => CE_Utility.MakeCasingFilth(new IntVec3(1), Caster.Map!);

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ExternalCallDropCasing(int randomSeedOffset = -1) =>
            CE_Utility.MakeCasingFilth(new IntVec3(1), Caster.Map!);
    }

    internal sealed class CompAmmoUser(CompInventory inventory) : ThingComp
    {
        public ThingWithComps? Chosen { get; private set; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal void TryStartReload()
        {
            if (!DebugSettings.godMode)
                DoOutOfAmmoAction();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void DoOutOfAmmoAction()
        {
            if (!DebugSettings.godMode)
                Chosen = inventory.TryFindViableWeapon();
        }
    }
}

namespace SeedsPlease
{
    internal sealed class WorkGiver_GrowerSowWithSeeds
    {
        public string? PlanterTag;
        public Thing Carried = new();
        public ThingDef Plant = new();
        public bool PlanterMatched;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal Job? JobOnCell(Pawn pawn, IntVec3 cell, bool forced)
        {
            PlanterMatched = PlanterTag!.Contains("Fungiponics") || PlanterTag.Contains("Hydroponic");
            var job = new Job(1, default) { plantDefToSow = Plant };
            return Carried.def == job.targetB.Thing!.def ? job : null;
        }
    }
}

namespace SK
{
    internal sealed class Building_XenonIonTurbine : ThingWithComps
    {
        public int HeatTicks { get; private set; }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void Tick()
        {
            base.Tick();
            if (Map == null)
                throw new InvalidOperationException("Missing turbine map.");
            HeatTicks++;
        }
    }

    internal sealed class Building_AntimatterReactor : ThingWithComps
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void Tick()
        {
            base.Tick();
            if (Map == null)
                throw new InvalidOperationException("Missing reactor map.");
        }
    }
}
