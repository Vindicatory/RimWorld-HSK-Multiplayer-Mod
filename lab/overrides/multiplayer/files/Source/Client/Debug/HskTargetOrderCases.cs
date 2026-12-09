using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Multiplayer.Client.Patches;
using Multiplayer.Client.Util;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareTargetOrderFixtures(HskFullGameplay game, Map map, HskFixtureFootprint<IntVec3> footprint,
        List<Thing> created)
    {
        if (ModsConfig.AnomalyActive && Building("deactivation-obelisk", "WarpedObelisk_Mutator", null) is { } obelisk &&
            obelisk.GetComp<CompStudyUnlocks>() is { } study && obelisk.GetComp<CompObeliskDeactivationInteractor>() is { } deactivator)
        {
            study.nextIndex = study.studyProgress = study.Props.studyNotes.Count;
            var site = CandidateCells(map).Where(cell => cell.InHorDistOf(obelisk.Position, 12f))
                .FirstOrFallback(cell => footprint.TryReserve(new[] { cell }), IntVec3.Invalid);
            if (site.IsValid)
            {
                var shards = ThingMaker.MakeThing(ThingDefOf.Shard);
                shards.stackCount = deactivator.Props.shardsRequired;
                Keep("deactivation-shards", GenSpawn.Spawn(shards, site, map));
            }
        }
        if (ModsConfig.AnomalyActive && game.ExtraFixtures.GetValueOrDefault("mp-device-advanced-noble") is Pawn haunted &&
            haunted.RaceProps.unnaturalCorpseDef != null)
        {
            var site = CandidateCells(map).FirstOrFallback(cell => footprint.TryReserve(new[] { cell }), IntVec3.Invalid);
            if (site.IsValid)
            {
                var corpse = MakeUnnaturalCorpseFixture(haunted);
                game.UnnaturalCorpseCopy = corpse.InnerPawn;
                var tracker = new UnnaturalCorpseTracker(haunted, corpse);
                tracker.research = tracker.researchToDestroy;
                GenSpawn.Spawn(corpse, site, map);
                corpse.SetForbidden(false, false);
                Keep("studied-unnatural-corpse", corpse);
            }
        }
        var rocketswarm = DefDatabase<ThingDef>.AllDefsListForReading.Where(def =>
            typeof(Building_TurretGun).IsAssignableFrom(def.thingClass) && def.HasComp(typeof(CompInteractableRocketswarmLauncher)))
            .OrderBy(def => def.defName.StartsWith("HSKLabNative_", StringComparison.Ordinal)).ThenBy(def => def.defName, StringComparer.Ordinal).FirstOrDefault();
        if (rocketswarm != null && Building("rocketswarm", rocketswarm.defName, Faction.OfPlayer) is { } launcher)
        {
            if (launcher.TryGetComp<CompRefuelable>() is { } fuel) fuel.Refuel(fuel.Props.fuelCapacity);
            if (launcher.TryGetComp<CompPowerTrader>() is { } power) power.PowerOn = true;
        }

        Building Building(string key, string name, Faction faction)
        {
            if (DefDatabase<ThingDef>.GetNamedSilentFail(name) is not { } def || !typeof(Building).IsAssignableFrom(def.thingClass))
                return null;
            var site = FindBuildingSite(map, footprint, def);
            if (!site.Building.IsValid) return null;
            var building = SpawnBuilding(map, def, site.Building, faction, created);
            Keep(key, building, addCreated: false);
            return building;
        }

        void Keep(string key, Thing thing, bool addCreated = true)
        {
            if (addCreated) created.Add(thing);
            game.ExtraIds.Add(thing.thingIDNumber);
            game.ExtraFixtures.Add("mp-device-advanced-" + key, thing);
        }
    }

    private static UnnaturalCorpse MakeUnnaturalCorpseFixture(Pawn pawn)
    {
        var appearance = pawn.AllComps.FirstOrDefault(comp => comp.GetType().FullName == HskAlienPawnCopy.ComponentTypeName);
        if (appearance == null) return AnomalyUtility.MakeUnnaturalCorpse(pawn);

        // Reproduce cloning a pawn whose add-on graphics have not been resolved on either peer.
        var fields = new[] { "addonVariants", "addonColors" }.Select(name => AccessTools.Field(appearance.GetType(), name))
            .Where(field => field != null).Select(field => (Field: field, Value: field.GetValue(appearance))).ToArray();
        try
        {
            foreach (var field in fields) field.Field.SetValue(appearance, null);
            return AnomalyUtility.MakeUnnaturalCorpse(pawn);
        }
        finally
        {
            foreach (var field in fields) field.Field.SetValue(appearance, field.Value);
        }
    }
}

internal static partial class HskCommandScenarios
{
    private static void ClearFixtureCast(Pawn pawn)
    {
        if (pawn?.stances?.curStance is not Stance_Warmup warmup) return;
        warmup.verb?.Reset();
        pawn.stances.SetStance(new Stance_Mobile());
    }

    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> TargetOrderCases()
        {
            yield return ("mp-void-monolith-inspect-menu", run => run.MonolithInspectMenu());
            yield return ("mp-obelisk-deactivation-order", run => run.ObeliskDeactivationOrder());
            yield return ("mp-unnatural-corpse-deactivation-order", run => run.UnnaturalCorpseDeactivationOrder());
            yield return ("mp-melee-verb-order", run => run.OrderMeleeVerb());
            yield return ("mp-ability-queue-local-destination", run => run.QueueLocalAbility());
            yield return ("mp-ability-queue-world-destination", run => run.QueueWorldAbility());
            yield return ("mp-ability-start-warmup", run => run.StartAbilityWarmup());
            yield return ("mp-rocketswarm-confirm-target", run => run.RocketswarmOrder());
        }

        private Pawn TargetOrderWorker => AdvancedFixture("worker") as Pawn;

        private Ability TargetOrderAbility(string name) => TargetOrderWorker?.abilities?.abilities.FirstOrDefault(ability =>
            ability.def.defName == name);

        private Prepared MonolithInspectMenu()
        {
            if (TargetOrderWorker is not { Spawned: true, Downed: false } worker || !ModsConfig.AnomalyActive || Find.Anomaly.Level != 0 ||
                map.listerThings.AllThings.OfType<Building_VoidMonolith>().FirstOrDefault() is not { } monolith ||
                monolith.TryGetComp<CompProximityLetter>() is not { } proximity ||
                !worker.CanReach(monolith, PathEndMode.InteractionCell, Danger.Deadly))
                return Prepared.Skip("no-monolith-inspection-menu");
            var entry = RegisteredLambda(typeof(Building_VoidMonolith), nameof(Building_VoidMonolith.GetFloatMenuOptions), 0);
            var initial = proximity.letterSent;
            colonyCleanup.Add((() => proximity.letterSent != initial, () => proximity.letterSent = initial));
            return WithAdvancedJobCleanup(monolith, new Step(players[1], null, entry, () => () => monolith.GetFloatMenuOptions(worker)
                .Single(option => option.action?.Method == entry && !option.Disabled).action(),
                () => (proximity.letterSent && worker.jobs.AllJobs().Any(job =>
                    job.def == JobDefOf.InvestigateMonolith && job.targetA.Thing == monolith)).ToString(), "True",
                TargetMatches: target => target?.GetType() == entry.DeclaringType));
        }

        private Prepared ObeliskDeactivationOrder()
        {
            if (TargetOrderWorker is not { Spawned: true, Downed: false } worker ||
                AdvancedFixture("deactivation-obelisk") is not ThingWithComps { Spawned: true } obelisk ||
                obelisk.GetComp<CompObeliskDeactivationInteractor>() is not { } comp ||
                AdvancedFixture("deactivation-shards") is not { Spawned: true } shards ||
                !comp.ValidateTarget(new LocalTargetInfo(worker), false)) return Prepared.Skip("no-ready-obelisk-and-shards");
            return WithAdvancedJobCleanup(obelisk, InvokeStep(1, comp,
                Command(typeof(CompObeliskDeactivationInteractor), nameof(ITargetingSource.OrderForceTarget)),
                () => new object[] { new LocalTargetInfo(worker) }, () => worker.jobs.AllJobs().Any(job =>
                    job.def == JobDefOf.InteractThing && job.targetA.Thing == obelisk && job.targetB.Thing == shards &&
                    job.count == comp.Props.shardsRequired && job.playerForced).ToString(), "True"));
        }

        private Prepared UnnaturalCorpseDeactivationOrder()
        {
            if (TargetOrderWorker is not { Spawned: true, Downed: false } worker ||
                AdvancedFixture("studied-unnatural-corpse") is not UnnaturalCorpse { Spawned: true, Tracker.CanDestroyViaResearch: true } corpse ||
                corpse.TryGetComp<CompDisableUnnaturalCorpse>() is not { } comp ||
                !comp.ValidateTarget(new LocalTargetInfo(worker), false)) return Prepared.Skip("no-studied-unnatural-corpse");
            return WithAdvancedJobCleanup(corpse, InvokeStep(1, comp,
                Command(typeof(CompDisableUnnaturalCorpse), nameof(ITargetingSource.OrderForceTarget)),
                () => new object[] { new LocalTargetInfo(worker) }, () => worker.jobs.AllJobs().Any(job =>
                    job.def == JobDefOf.InteractThing && job.targetA.Thing == corpse && job.playerForced).ToString(), "True"));
        }

        private Prepared OrderMeleeVerb()
        {
            if (TargetOrderWorker is not { Spawned: true, Downed: false } worker || worker.WorkTagIsDisabled(WorkTags.Violent) ||
                AdvancedFixture("recipient") is not Pawn { Spawned: true } recipient ||
                worker.verbTracker.AllVerbs.FirstOrDefault(candidate => candidate.verbProps.IsMeleeAttack &&
                    AccessTools.Method(candidate.GetType(), nameof(Verb.OrderForceTarget)).DeclaringType == typeof(Verb)) is not { } verb)
                return Prepared.Skip("no-base-melee-verb-and-target");
            return WithAdvancedJobCleanup(worker, InvokeStep(1, verb, Command(typeof(Verb), nameof(Verb.OrderForceTarget)),
                () => new object[] { new LocalTargetInfo(recipient) }, () => worker.jobs.AllJobs().Any(job =>
                    job.def == JobDefOf.AttackMelee && job.targetA.Thing == recipient && job.playerForced).ToString(), "True"));
        }

        private Prepared QueueLocalAbility()
        {
            if (TargetOrderWorker is not { Spawned: true, Downed: false } worker || TargetOrderAbility("Skip") is not { } ability)
                return Prepared.Skip("no-local-destination-ability");
            var target = new LocalTargetInfo(worker);
            var cell = GenRadial.RadialCellsAround(worker.Position, 6f, false).FirstOrFallback(candidate =>
                candidate.InBounds(map) && candidate.Standable(map) && !candidate.Fogged(map), IntVec3.Invalid);
            if (!cell.IsValid || !ability.CanQueueCast || !ability.CanApplyOn(target)) return Prepared.Skip("invalid-local-destination");
            var destination = new LocalTargetInfo(cell);
            var entry = MpMethodUtil.GetLambda(typeof(Ability), nameof(Ability.QueueCastingJob),
                parentArgs: new[] { typeof(LocalTargetInfo), typeof(LocalTargetInfo) }, lambdaOrdinal: 0);
            RequireRegistration(entry);
            return WithAdvancedJobCleanup(worker, new Step(players[1], null, entry, () => () => ability.QueueCastingJob(target, destination),
                () => worker.jobs.AllJobs().Any(job => job.ability == ability && job.verbToUse == ability.verb &&
                    job.targetA == target && job.targetB == destination).ToString(), "True",
                TargetMatches: value => value?.GetType() == entry.DeclaringType));
        }

        private Prepared QueueWorldAbility()
        {
            if (TargetOrderWorker is not { Spawned: true, Downed: false } worker || TargetOrderAbility("Farskip") is not { } ability ||
                !ability.CanQueueCast || fixtures.SettlementTest != null || FindSettlementTile(map) < 0)
                return Prepared.Skip("no-world-destination-ability");
            var entry = MpMethodUtil.GetLambda(typeof(Ability), nameof(Ability.QueueCastingJob),
                parentArgs: new[] { typeof(GlobalTargetInfo) }, lambdaOrdinal: 0);
            RequireRegistration(entry);
            Caravan destination = null;
            GlobalTargetInfo Target() => new(destination);
            colonyCleanup.Add((() => fixtures.SettlementTest != null, () => ClearSettlementFixture(fixtures, map)));
            return new Prepared(new Queue<Step>(new[]
            {
                SessionFixtureStep(SessionFixtureAction.CreateSettlementCaravan, () =>
                    ((destination = fixtures.SettlementTest?.Pawn.GetCaravan()) != null && ability.CanApplyOn(Target())).ToString(), "True"),
                new Step(players[1], null, entry, () => () => ability.QueueCastingJob(Target()),
                    () => worker.jobs.AllJobs().Any(job => job.ability == ability && job.verbToUse == ability.verb &&
                        job.globalTarget.WorldObject == destination).ToString(), "True", TargetMatches: value => value?.GetType() == entry.DeclaringType),
                SessionFixtureStep(SessionFixtureAction.ClearAdvancedActionJobs, () => (!worker.jobs.AllJobs().Any()).ToString(), "True"),
                SessionFixtureStep(SessionFixtureAction.RemoveSettlementFixture, () => (fixtures.SettlementTest == null).ToString(), "True"),
            }), worker.thingIDNumber);
        }

        private Prepared StartAbilityWarmup()
        {
            if (TargetOrderWorker is not { Spawned: true, Downed: false } worker || TargetOrderAbility("Beckon")?.verb is not { } verb ||
                AdvancedFixture("recipient") is not Pawn { Spawned: true } recipient || verb.verbProps.warmupTime <= 0f ||
                !verb.CanHitTarget(new LocalTargetInfo(recipient))) return Prepared.Skip("no-valid-warmup-cast");
            var entry = AccessTools.DeclaredMethod(typeof(Verb), nameof(Verb.TryStartCastOn),
                new[] { typeof(LocalTargetInfo), typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
            RequireRegistration(entry);
            colonyCleanup.Add((() => worker.stances.curStance is Stance_Warmup, () => ClearFixtureCast(worker)));
            return WithAdvancedJobCleanup(worker, InvokeStep(1, verb, entry,
                () => new object[] { new LocalTargetInfo(recipient), false, true, false, false },
                () => (worker.stances.curStance is Stance_Warmup warmup && warmup.verb == verb &&
                    warmup.focusTarg.Thing == recipient && recipient.Spawned).ToString(), "True"));
        }

        private Prepared RocketswarmOrder()
        {
            if (AdvancedFixture("rocketswarm") is not Building_TurretGun { Spawned: true } launcher ||
                launcher.TryGetComp<CompInteractableRocketswarmLauncher>() is not { } comp ||
                TargetOrderWorker is not { Spawned: true, Downed: false } worker || !comp.CanInteract(worker).Accepted)
                return Prepared.Skip("no-rocketswarm-and-user");
            var cell = GenRadial.RadialCellsAround(launcher.Position, 24f, false).FirstOrFallback(candidate =>
                candidate.InBounds(map) && candidate.DistanceToSquared(launcher.Position) > 49 && !candidate.Fogged(map) &&
                launcher.AttackVerb.CanHitTarget(new LocalTargetInfo(candidate)), IntVec3.Invalid);
            if (!cell.IsValid) return Prepared.Skip("no-rocketswarm-aim-cell");
            var entry = RegisteredLambda(typeof(CompInteractableRocketswarmLauncher), "TargetLocation", 0);
            var order = Command(typeof(Building_TurretGun), nameof(Building_TurretGun.OrderAttack));
            colonyCleanup.Add((() => launcher.ForcedTarget.IsValid, () => launcher.ResetForcedTarget()));
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(0, launcher, order, () => new object[] { new LocalTargetInfo(cell) },
                    () => (launcher.ForcedTarget.Cell == cell).ToString(), "True"),
                CapturedCallback(1, launcher, entry, () => CallbackTarget(entry.DeclaringType, ("<>4__this", comp), ("caster", worker)),
                    () => launcher.ForcedTarget.Cell == cell && worker.jobs.AllJobs().Any(job =>
                        job.def == JobDefOf.InteractThing && job.targetA.Thing == launcher)),
                SessionFixtureStep(SessionFixtureAction.ClearAdvancedActionJobs, () =>
                    (!worker.jobs.AllJobs().Any() && !launcher.ForcedTarget.IsValid).ToString(), "True"),
            }), launcher.thingIDNumber);
        }

        private Prepared ChooseTransferPlatform()
        {
            if (TargetOrderWorker is not { Spawned: true, Downed: false } worker || PawnOrderFixture("transfer-entity") is not Pawn entity ||
                entity.TryGetComp<CompHoldingPlatformTarget>() is not { HeldPlatform: Building_HoldingPlatform source, targetHolder: null } holding ||
                PawnOrderFixture("transfer-destination-platform") is not Building_HoldingPlatform { Spawned: true, HeldPawn: null } destination ||
                !worker.CanReserveAndReach(destination, PathEndMode.Touch, Danger.Deadly))
                return Prepared.Skip("no-occupied-and-free-holding-platforms");
            var original = holding.targetHolder;
            var entry = RegisteredLambda(typeof(StudyUtility), nameof(StudyUtility.TargetHoldingPlatformForEntity), 2);
            colonyCleanup.Add((() => holding.targetHolder != original, () => holding.targetHolder = original));
            colonyCleanup.Add((() => worker.jobs.AllJobs().Any(job => job.def == JobDefOf.TransferBetweenEntityHolders &&
                job.targetC.Thing == entity), () => HskFullGameplay.StopFixtureJob(worker)));
            return WithAdvancedJobCleanup(source, new Step(players[1], null, entry, () => () => entry.Invoke(
                CallbackTarget(entry.DeclaringType, ("carrier", worker), ("entity", entity), ("transferBetweenPlatforms", true),
                    ("sourcePlatform", source)), new object[] { new LocalTargetInfo(destination) }),
                () => (holding.HeldPlatform == source && holding.targetHolder == destination && worker.jobs.AllJobs().Any(job =>
                    job.def == JobDefOf.TransferBetweenEntityHolders && job.targetA.Thing == source &&
                    job.targetB.Thing == destination && job.targetC.Thing == entity)).ToString(), "True",
                TargetMatches: value => value?.GetType() == entry.DeclaringType));
        }
    }
}
