using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Multiplayer.Client.Persistent;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareSpecialTargetFixtures(HskFullGameplay game, Map map,
        HskFixtureFootprint<IntVec3> footprint, List<Thing> created)
    {
        PrepareDryad();

        PrepareAnimaTree();

        if (ModsConfig.BiotechActive && DefDatabase<AbilityDef>.GetNamedSilentFail("Longjump") is { } jump &&
            DefDatabase<GeneDef>.GetNamedSilentFail("Hemogenic") is { } hemogenic &&
            ReserveCell() is { IsValid: true } jumperCell)
        {
            var jumper = SpawnPawn(map, jumperCell, pawn => pawn.DevelopmentalStage.Adult() && pawn.genes != null, created);
            jumper.genes.AddGene(hemogenic, xenogene: true);
            jumper.abilities.GainAbility(jump);
            Keep("jumper", jumper, addCreated: false);
        }

        IntVec3 ReserveCell() => CandidateCells(map).FirstOrFallback(cell => footprint.TryReserve(new[] { cell }), IntVec3.Invalid);

        void PrepareDryad()
        {
            if (!ModsConfig.IdeologyActive || DefDatabase<PawnKindDef>.GetNamedSilentFail("Dryad_Basic") is not { } kind ||
                DefDatabase<ThingDef>.GetNamedSilentFail("Plant_TreeGauranlen") is not { } def ||
                def.GetCompProperties<CompProperties_TreeConnection>() == null)
                return;

            var site = CandidateCells(map)
                .Where(cell => cell.InBounds(map) && !cell.Roofed(map))
                .FirstOrFallback(cell => footprint.TryReserve(new[]
                {
                    (cell, HskFixtureSurface.Soil),
                    (cell + IntVec3.North, HskFixtureSurface.Concrete),
                    (cell + IntVec3.South, HskFixtureSurface.Concrete),
                }), IntVec3.Invalid);
            if (!site.IsValid)
                return;

            var tree = (Plant)ThingMaker.MakeThing(def);
            tree.Growth = 1f;
            Keep("dryad-tree", tree);
            GenSpawn.Spawn(tree, site, map);
            var caretaker = SpawnPawn(map, site + IntVec3.North, pawn => pawn.connections != null, created);
            Keep("dryad-caretaker", caretaker, addCreated: false);
            var connection = tree.GetComp<CompTreeConnection>();
            connection.ConnectToPawn(caretaker, 1f);
            var dryad = connection.GenerateNewDryad(kind);
            Keep("dryad", dryad);
            GenSpawn.Spawn(dryad, site + IntVec3.South, map);
        }

        void PrepareAnimaTree()
        {
            if (!ModsConfig.RoyaltyActive || DefDatabase<ThingDef>.GetNamedSilentFail("Plant_TreeAnima") is not { } def ||
                def.GetCompProperties<CompProperties_Psylinkable>() is not { requiredFocus: { } focus } link ||
                link.requiredSubplantCountPerPsylinkLevel is not { Count: > 0 } required || required[0] < 0) return;
            IntVec3 pawnCell = IntVec3.Invalid;
            IntVec3[] cells = null;
            var cell = CandidateCells(map).FirstOrFallback(candidate =>
            {
                if (candidate.Roofed(map)) return false;
                foreach (var offset in GenAdj.CardinalDirections)
                {
                    var spot = candidate + offset * 3;
                    if (!spot.InBounds(map) || spot.Roofed(map)) continue;
                    var grassCells = GenRadial.RadialCellsAround(candidate, 7f, false)
                        .Where(tile => tile.InBounds(map) && !tile.Roofed(map));
                    var access = Enumerable.Range(0, 4).Select(distance => candidate + offset * distance);
                    cells = footprint.ReserveCluster(access, grassCells, required[0]);
                    if (cells == null) continue;
                    pawnCell = spot;
                    return true;
                }
                return false;
            }, IntVec3.Invalid);
            if (!cell.IsValid) return;
            var tree = (Plant)ThingMaker.MakeThing(def);
            tree.Growth = 1f;
            GenSpawn.Spawn(tree, cell, map);
            Keep("anima-tree", tree);
            if (tree.TryGetComp<CompSpawnSubplant>() is not { } grass) return;

            var pawn = SpawnPawn(map, pawnCell, actor => actor.DevelopmentalStage.Adult() && actor.story != null &&
                actor.GetPsylinkLevel() == 0 && actor.GetStatValue(StatDefOf.PsychicSensitivity) > 0f, created);
            if (!focus.CanPawnUse(pawn))
            {
                var history = DefDatabase<BackstoryDef>.AllDefsListForReading.FirstOrDefault(story =>
                    story.slot == BackstorySlot.Childhood && focus.requiredBackstoriesAny.Any(requirement =>
                        requirement.slot == story.slot && story.spawnCategories.Contains(requirement.categoryName)));
                if (history != null) pawn.story.Childhood = history;
                MeditationFocusTypeAvailabilityCache.ClearFor(pawn);
            }
            Keep("anima-linker", pawn, addCreated: false);
            foreach (var tile in cells)
            {
                var plant = (Plant)ThingMaker.MakeThing(grass.Props.subplant);
                plant.Growth = 1f;
                GenSpawn.Spawn(plant, tile, map);
                grass.SubplantsForReading.Add(plant);
                Keep($"anima-grass-{plant.thingIDNumber}", plant);
            }
        }

        void Keep(string key, Thing thing, bool addCreated = true)
        {
            if (addCreated) created.Add(thing);
            game.ExtraIds.Add(thing.thingIDNumber);
            game.ExtraFixtures.Add("mp-device-special-" + key, thing);
        }
    }
}

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> SpecialTargetCases()
        {
            yield return ("mp-dryad-healing-pod-toggle", run => run.ToggleDryadHealing());
            yield return ("mp-mech-builtin-turret-toggle", run => run.ToggleMechTurret());
            yield return ("mp-anima-tree-linking-menu", run => run.OpenAnimaLinking());
            yield return ("mp-longjump-order", run => run.OrderLongjump());
            yield return ("mp-psycast-select-destination", run => run.OrderSkipDestination());
        }

        private Thing SpecialTargetFixture(string key) => DeviceFixture("special-" + key);

        private Prepared ToggleDryadHealing()
        {
            if (SpecialTargetFixture("dryad") is not Pawn { Spawned: true, connections: { } tracker } pawn ||
                SpecialTargetFixture("dryad-tree") is not { Spawned: true } tree)
                return Prepared.Skip("no-dryad-and-gauranlen-tree");

            if (!tracker.ConnectedThings.Contains(tree) || pawn.Faction != Faction.OfPlayer)
                throw new InvalidOperationException("The healing-pod fixture is missing its player faction or Gauranlen connection.");

            return DeviceToggle(pawn, tracker, "<GetGizmos>b__9_3", tracker.GetGizmos, () => pawn.mindState.returnToHealingPod);
        }

        private Prepared ToggleMechTurret() => SettingFixture("carrier") is Pawn { Spawned: true, IsColonyMechPlayerControlled: true } mech &&
            mech.TryGetComp<CompTurretGun>() is { } turret
            ? DeviceToggle(mech, turret, "<CompGetGizmosExtra>b__37_1", turret.CompGetGizmosExtra, () => turret.fireAtWill)
            : Prepared.Skip("no-controlled-mech-with-built-in-turret");

        private Prepared OpenAnimaLinking()
        {
            var manager = map.MpComp().sessionManager;
            if (SpecialTargetFixture("anima-tree") is not Plant { Spawned: true } tree || tree.TryGetComp<CompPsylinkable>() is not { } link ||
                SpecialTargetFixture("anima-linker") is not Pawn { Spawned: true, Drafted: false } pawn ||
                pawn.Ideo?.GetPrecept(PreceptDefOf.AnimaTreeLinking) is not Precept_Ritual ritual ||
                manager.GetFirstOfType<RitualSession>() != null)
                return Prepared.Skip("no-anima-link-setup-or-ritual");
            var acceptance = link.CanPsylink(pawn);
            if (!acceptance.Accepted)
                return Prepared.Skip($"anima-link-rejected:{acceptance.Reason}");
            var entry = RegisteredLambda(typeof(CompPsylinkable), nameof(CompPsylinkable.CompFloatMenuOptions), 0);
            RitualSession opened = null;
            int originalLink = pawn.GetPsylinkLevel();
            int originalGrass = tree.GetComp<CompSpawnSubplant>().SubplantsForReading.Count;
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[1], null, entry, () => () => link.CompFloatMenuOptions(pawn).Single(option =>
                    !option.Disabled && option.action?.Method == entry).action(), () =>
                    ((opened = manager.GetFirstOfType<RitualSession>())?.data.ritual == ritual && opened.data.target.Thing == tree &&
                        opened.data.assignments.RoleForPawn(pawn)?.id == "organizer").ToString(), "True",
                    TargetMatches: target => target?.GetType() == entry.DeclaringType),
                SessionEdit(0, Command(typeof(RitualSession), nameof(RitualSession.Remove)), () => opened,
                    () => (manager.GetFirstOfType<RitualSession>() == null && pawn.GetPsylinkLevel() == originalLink &&
                        tree.GetComp<CompSpawnSubplant>().SubplantsForReading.Count == originalGrass).ToString(), "True"),
            }), tree.thingIDNumber);
        }

        private Prepared OrderLongjump()
        {
            if (SpecialTargetFixture("jumper") is not Pawn { Spawned: true } pawn ||
                pawn.abilities?.abilities.FirstOrDefault(ability => ability.def.defName == "Longjump")?.verb is not Verb_CastAbilityJump verb)
                return Prepared.Skip("no-longjump-ability");
            return OrderJumpVerb(pawn, verb, typeof(Verb_CastAbilityJump), 8f);
        }

        private Prepared OrderJumpVerb(Pawn pawn, Verb verb, Type type, float radius)
        {
            var cell = HskFixtureFootprint<IntVec3>.FindJumpTarget(GenRadial.RadialCellsAround(pawn.Position, radius, false), candidate =>
                candidate.InBounds(map) && candidate.Standable(map) && !candidate.Fogged(map) &&
                candidate.DistanceToSquared(pawn.Position) >= 16 && verb.CanHitTarget(new LocalTargetInfo(candidate)) &&
                verb.ValidateTarget(new LocalTargetInfo(candidate), false), candidate =>
                    RCellFinder.BestOrderedGotoDestNear(candidate, pawn, landing => JumpUtility.ValidJumpTarget(map, landing) &&
                        JumpUtility.CanHitTargetFrom(pawn, pawn.Position, landing, verb.EffectiveRange)), IntVec3.Invalid);
            if (!cell.IsValid) return Prepared.Skip("no-valid-ability-cell");
            var target = new LocalTargetInfo(cell);
            colonyCleanup.Add((() => pawn.Spawned && pawn.jobs.AllJobs().Any(job => job.verbToUse == verb), () => HskFullGameplay.StopFixtureJob(pawn)));
            var order = InvokeStep(1, verb, Command(type, nameof(ITargetingSource.OrderForceTarget)),
                () => new object[] { target }, () => pawn.jobs.AllJobs().Any(job =>
                    job.def == JobDefOf.CastJump && job.verbToUse == verb && job.targetA == target).ToString(), "True");
            return type == typeof(Verb_Jump) ? WithAdvancedJobCleanup(pawn, order) : SingleDeviceStep(pawn, order);
        }

        private Prepared OrderSkipDestination()
        {
            if (TargetOrderWorker is not { Spawned: true } pawn || TargetOrderAbility("Skip") is not { verb: Verb_CastPsycast verb } ability ||
                ability.CompOfType<CompAbilityEffect_WithDest>() is not { } comp || !ability.CanQueueCast)
                return Prepared.Skip("no-two-stage-skip-ability");
            var target = new LocalTargetInfo(pawn);
            if (!verb.IsApplicableTo(target) || !verb.ValidateTarget(target, false)) return Prepared.Skip("no-valid-skip-subject");
            var cell = GenRadial.RadialCellsAround(pawn.Position, 7f, false).FirstOrFallback(candidate =>
                candidate.InBounds(map) && candidate.Standable(map) && !candidate.Fogged(map) && candidate.DistanceToSquared(pawn.Position) >= 9,
                IntVec3.Invalid);
            if (!cell.IsValid) return Prepared.Skip("no-valid-skip-destination");
            var destination = new LocalTargetInfo(cell);
            var chooseSubject = Command(typeof(Verb_CastPsycast), nameof(ITargetingSource.OrderForceTarget));
            var chooseDestination = Command(typeof(CompAbilityEffect_WithDest), nameof(ITargetingSource.OrderForceTarget));
            colonyCleanup.Add((() => comp.selectedTarget.IsValid, () => comp.SetTarget(LocalTargetInfo.Invalid)));
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, verb, chooseSubject, () => new object[] { target }, () => (comp.selectedTarget == target).ToString(), "True"),
                InvokeStep(1, comp, chooseDestination, () => new object[] { destination }, () => (!comp.selectedTarget.IsValid &&
                    pawn.jobs.AllJobs().Any(job => job.ability == ability && job.targetA == target && job.targetB == destination)).ToString(), "True"),
                SessionFixtureStep(SessionFixtureAction.ClearAdvancedActionJobs, () => (!pawn.jobs.AllJobs().Any()).ToString(), "True"),
            }), pawn.thingIDNumber);
        }
    }
}
