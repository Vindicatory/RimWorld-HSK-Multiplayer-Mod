using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareCeSpecialOrders(HskFullGameplay game, Map map, HskFixtureFootprint<IntVec3> footprint, List<Thing> created)
    {
        foreach (string name in new[] { "Verb_LaunchProjectileStaticCE", "Verb_ShootCEOneUseStatic" })
        {
            var type = AccessTools.TypeByName("CombatExtended." + name);
            var definition = DefDatabase<ThingDef>.AllDefsListForReading
                .Where(d => d.IsApparel && d.GetCompProperties<CompProperties_ApparelVerbOwner>() != null &&
                    d.Verbs?.Any(v => v.verbClass == type && v.hasStandardCommand && v.targetParams.canTargetLocations) == true)
                .OrderBy(d => d.defName, StringComparer.Ordinal).FirstOrDefault();
            if (definition == null) continue;
            var cell = CandidateCells(map).FirstOrFallback(c => footprint.TryReserve(new[] { c }), IntVec3.Invalid);
            if (!cell.IsValid) continue;
            var shooter = SpawnPawn(map, cell, p => !p.WorkTagIsDisabled(WorkTags.Violent), created);
            var item = (Apparel)ThingMaker.MakeThing(definition, GenStuff.DefaultStuffFor(definition));
            created.Add(item);
            shooter.apparel.Wear(item);
            shooter.drafter.Drafted = true;
            Keep("ce-" + name, shooter);
        }

        var propsType = AccessTools.TypeByName("CombatExtended.CompProperties_ArmorDurability");
        if (propsType == null) return;
        var repairable = AccessTools.Field(propsType, "Repairable");
        var ingredients = AccessTools.Field(propsType, "RepairIngredients");
        var target = DefDatabase<PawnKindDef>.AllDefsListForReading.Where(k => k.race?.race?.IsMechanoid == true)
            .OrderBy(k => k.defName, StringComparer.Ordinal)
            .Select(k => (Kind: k, Props: k.race.comps?.FirstOrDefault(propsType.IsInstanceOfType)))
            .FirstOrDefault(k => k.Props != null && (bool)repairable.GetValue(k.Props) &&
                ingredients.GetValue(k.Props) is List<ThingDefCountClass> { Count: >= 1 and <= 2 } mats &&
                mats.All(m => m.thingDef != null && m.count > 0 && m.count <= m.thingDef.stackLimit));
        if (target.Kind == null) return;

        var site = CandidateCells(map).FirstOrFallback(c =>
            footprint.TryReserve(new CellRect(c.x, c.z, 3, 2).Cells), IntVec3.Invalid);
        if (!site.IsValid) return;
        var materials = (List<ThingDefCountClass>)ingredients.GetValue(target.Props);
        var worker = SpawnPawn(map, site, p => !p.WorkTypeIsDisabled(WorkTypeDefOf.Crafting), created);
        var mech = PawnGenerator.GeneratePawn(new PawnGenerationRequest(target.Kind, Faction.OfPlayer,
            forceGenerateNewPawn: true, canGeneratePawnRelations: false, dontGiveWeapon: true));
        created.Add(mech);
        GenSpawn.Spawn(mech, site + new IntVec3(1, 0, 0), map);
        var comp = mech.AllComps.First(c => ReferenceEquals(c.props, target.Props));
        var durability = AccessTools.Field(comp.GetType(), "curDurability");
        durability.SetValue(comp, (float)durability.GetValue(comp) * 0.75f);
        for (int i = 0; i < materials.Count; i++)
        {
            var spec = materials[i];
            var item = ThingMaker.MakeThing(spec.thingDef, GenStuff.DefaultStuffFor(spec.thingDef));
            item.stackCount = spec.count;
            created.Add(item);
            Keep($"ce-armor-mat-{i}", GenSpawn.Spawn(item, site + new IntVec3(i, 0, 1), map));
        }
        Keep("ce-armor-repair-worker", worker);
        Keep("ce-damaged-armor", mech);

        void Keep(string name, Thing thing)
        {
            game.ExtraFixtures.Add(name, thing);
            game.ExtraIds.Add(thing.thingIDNumber);
        }
    }
}

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private Prepared PrepareCeApparelVerb(string name, JobDef order)
        {
            if (OrderFixture("ce-" + name) is not Pawn shooter) return Prepared.Skip("missing-apparel-weapon-fixture");
            var type = Ce(name);
            var verb = shooter.apparel.WornApparel.Select(a => a.GetComp<CompApparelVerbOwner>())
                .Where(c => c != null).SelectMany(c => c.AllVerbs).FirstOrDefault(type.IsInstanceOfType);
            if (verb == null || verb.CasterPawn != shooter) return Prepared.Skip("missing-usable-apparel-verb");
            float range = verb.verbProps.range;
            int Distance(IntVec3 cell) => cell.DistanceToSquared(shooter.Position);
            var candidates = range < GenRadial.MaxRadialPatternRadius
                ? GenRadial.RadialCellsAround(shooter.Position, range, false)
                : CellRect.WholeMap(map).Cells.OrderBy(Distance);
            var cell = HskFixtureFootprint<IntVec3>.FindApparelTarget(candidates, range, Distance,
                c => c.InBounds(map) && c.Standable(map) && !c.Fogged(map) && verb.CanHitTarget(new LocalTargetInfo(c)), IntVec3.Invalid);
            if (!cell.IsValid) return Prepared.Skip(FormattableString.Invariant(
                $"missing-apparel-target-cell:{name}|position={shooter.Position}|range={range}|minimum={verb.verbProps.minRange}"));
            var command = Command(type, "OrderForceTarget");
            string Read() => shooter.CurJob is { } job && job.def == order && job.targetA.Cell == cell && job.verbToUse == verb
                ? $"{cell.x},{cell.z}" : "missing-apparel-weapon-order";
            var step = new Step(players[1], verb, command, () => () => verb.OrderForceTarget(new LocalTargetInfo(cell)),
                Read, $"{cell.x},{cell.z}", () =>
                {
                    // Check the order without launching its projectile on this shared test map.
                    shooter.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
                    return "apparel-order-verified";
                });
            return new Prepared(new Queue<Step>(new[] { step }), shooter.thingIDNumber);
        }

        private Prepared PrepareCeArmorRepair()
        {
            if (OrderFixture("ce-damaged-armor") is not Pawn target ||
                OrderFixture("ce-armor-repair-worker") is not Pawn worker ||
                OrderFixture("ce-armor-mat-0") is not { } first)
                return Prepared.Skip("missing-natural-armor-fixture");
            var second = OrderFixture("ce-armor-mat-1") ?? first;
            var type = Ce("CompArmorDurability");
            var comp = target.AllComps.First(type.IsInstanceOfType);
            var method = Command(type, "StartJob");
            string Read() => worker.CurJob is { } job && job.def.defName == "RepairNaturalArmor" &&
                job.targetA.Thing == target && job.targetB.Thing == first && job.targetC.Thing == second
                ? $"{first.thingIDNumber}/{second.thingIDNumber}" : "missing-armor-repair-order";
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(0, comp, method, () => new object[] { worker, first, second }, Read,
                    $"{first.thingIDNumber}/{second.thingIDNumber}"),
            }), target.thingIDNumber);
        }

        private Prepared PrepareCeWornReload()
        {
            var pawn = OrderWorker;
            if (pawn == null || OrderFixture("ce-order-reload-apparel") is not Apparel apparel ||
                OrderFixture("ce-order-reload-extra") is not { } ammo)
                return Prepared.Skip("missing-worn-armor-reload-fixture");
            var comp = apparel.GetComp<CompApparelReloadable>();
            if (comp == null || comp.RemainingCharges >= comp.MaxCharges || !pawn.inventory.innerContainer.Contains(ammo))
                return Prepared.Skip("apparel-does-not-need-reload");
            var action = Command(Ce("HarmonyCE.Harmony_CompApparelVerbOwner_Charged_CompygetWornGizmosExtra"), "TryReloadArmor");
            var gizmo = Ce("Command_ReloadArmor");
            int count = Math.Min(ammo.stackCount, comp.MaxAmmoNeeded(allowForcedReload: true));
            int? previousJob = pawn.CurJob?.loadID;
            int previousCarry = CarriedAmmo(pawn, ammo.def);
            Action Control() => comp.CompGetWornGizmosExtra().OfType<Command_Action>()
                .FirstOrDefault(c => gizmo.IsInstanceOfType(c) && !c.Disabled)?.action;
            string Read()
            {
                int observed = ObserveApparelReload(pawn, apparel, ammo.def, previousJob, previousCarry);
                return observed > 0 ? observed.ToString() : "missing-worn-armor-reload-order:" + ReadJob(pawn);
            }
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[0], null, action, Control, Read, count.ToString()),
            }), apparel.thingIDNumber);
        }
    }
}
