using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareCeMechAmmo(HskFullGameplay game, Map map, HskFixtureFootprint<IntVec3> footprint, List<Thing> created)
    {
        var ammoType = AccessTools.TypeByName("CombatExtended.CompAmmoUser");
        var mechType = AccessTools.TypeByName("CombatExtended.CompMechAmmo");
        if (ammoType == null || mechType == null ||
            game.Rifle.AllComps.FirstOrDefault(ammoType.IsInstanceOfType) is not { } rifleAmmo ||
            AccessTools.Property(ammoType, "CurrentAmmo").GetValue(rifleAmmo) is not ThingDef ammoDef)
            return;
        var kind = DefDatabase<PawnKindDef>.AllDefsListForReading
            .Where(k => k.race?.race?.IsMechanoid == true &&
                k.race.comps?.Any(c => mechType.IsAssignableFrom(c.compClass)) == true)
            .OrderBy(k => k.defName, StringComparer.Ordinal).FirstOrDefault();
        if (kind == null) return;
        var origin = CandidateCells(map).FirstOrFallback(c =>
            footprint.TryReserve(new CellRect(c.x, c.z, 3, 2).Cells), IntVec3.Invalid);
        if (!origin.IsValid) return;

        var reset = AccessTools.Method(ammoType, "ResetAmmoCount");
        var magazine = AccessTools.Property(ammoType, "MagSize");
        var loadouts = AccessTools.Property(mechType, "Loadouts");
        for (int i = 0; i < 2; i++)
        {
            var mech = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, Faction.OfPlayer, forceGenerateNewPawn: true,
                canGeneratePawnRelations: false, dontGiveWeapon: true));
            created.Add(mech);
            if (mech.equipment == null || mech.drafter == null)
            {
                mech.Destroy();
                continue;
            }
            var weapon = (ThingWithComps)ThingMaker.MakeThing(game.Rifle.def, game.Rifle.Stuff);
            created.Add(weapon);
            mech.equipment.AddEquipment(weapon);
            var user = weapon.AllComps.First(ammoType.IsInstanceOfType);
            reset.Invoke(user, new object[] { ammoDef });
            var mechAmmo = mech.AllComps.First(mechType.IsInstanceOfType);
            ((IDictionary)loadouts.GetValue(mechAmmo))[ammoDef] = i == 0 ? 2 : 1;

            var cell = origin + new IntVec3(i * 2, 0, 0);
            GenSpawn.Spawn(mech, cell, map);
            mech.drafter.Drafted = true;
            mech.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait), JobCondition.InterruptForced);
            var stack = ThingMaker.MakeThing(ammoDef);
            created.Add(stack);
            stack.stackCount = Math.Min(ammoDef.stackLimit, (int)magazine.GetValue(user) * 3);
            Keep($"ce-mech-ammo-pawn-{i}", mech);
            Keep($"ce-mech-ammo-stack-{i}", GenSpawn.Spawn(stack, cell + new IntVec3(0, 0, 1), map));
        }

        void Keep(string key, Thing thing)
        {
            game.ExtraFixtures.Add(key, thing);
            game.ExtraIds.Add(thing.thingIDNumber);
        }
    }
}

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private Prepared PrepareMechAmmoOrder()
        {
            if (OrderFixture("ce-mech-ammo-pawn-0") is not Pawn pawn ||
                OrderFixture("ce-mech-ammo-stack-0") is not { } stack)
                return Prepared.Skip("missing-mech-ammo-order-fixture");
            var type = Ce("CompMechAmmo");
            var mechAmmo = pawn.AllComps.First(type.IsInstanceOfType);
            var ammoUser = Property(mechAmmo, "AmmoUser");
            int magazines = (int)((IDictionary)Property(mechAmmo, "Loadouts"))[stack.def];
            int count = magazines * (int)Property(ammoUser, "MagSize") - (int)Property(ammoUser, "CurMagCount") -
                pawn.inventory.innerContainer.TotalStackCountOfDef(stack.def);
            if (count <= 0 || count > stack.stackCount) return Prepared.Skip("fixture-ammo-within-loadout");
            var command = Command(type, "TakeAmmoNow");
            Action Control() => mechAmmo.CompGetGizmosExtra().OfType<Command_Action>()
                .FirstOrDefault(g => !g.Disabled && g.action?.Method == command)?.action;
            string Read() => string.Join(",", pawn.jobs.AllJobs()
                .Where(job => job.def.defName == "MTA_TakeAmmo")
                .Select(job => $"{job.targetA.Thing?.thingIDNumber}/{job.count}"));
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[1], mechAmmo, command, Control, Read, $"{stack.thingIDNumber}/{count}"),
            }), pawn.thingIDNumber);
        }

        private Prepared PrepareMechAmmoConfiguration()
        {
            if (OrderFixture("ce-mech-ammo-pawn-0") is not Pawn first ||
                OrderFixture("ce-mech-ammo-pawn-1") is not Pawn second ||
                OrderFixture("ce-mech-ammo-stack-0") is not { } stack)
                return Prepared.Skip("missing-mech-ammo-configuration-fixture");
            var type = Ce("CompMechAmmo");
            var a = first.AllComps.First(type.IsInstanceOfType);
            var b = second.AllComps.First(type.IsInstanceOfType);
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(type));
            list.Add(a);
            list.Add(b);
            IDictionary Requested(int magazines)
            {
                var values = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(Ce("AmmoDef"), typeof(int)));
                values[stack.def] = magazines;
                return values;
            }
            int Magazines(object mech) => (int)((IDictionary)Property(mech, "Loadouts"))[stack.def];
            int initialSecond = Magazines(b);
            string Read() => $"{Magazines(a)}/{Magazines(b)}";
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(0, null, Command(Ce("Dialog_SetMagCount"), "SetMagCount"),
                    () => new object[] { a, Requested(3) }, Read, $"3/{initialSecond}"),
                InvokeStep(1, null, Command(Ce("Dialog_SetMagCountBatched"), "SetMagCount"),
                    () => new object[] { list, Requested(4) }, Read, "4/4"),
            }), first.thingIDNumber);
        }
    }
}
