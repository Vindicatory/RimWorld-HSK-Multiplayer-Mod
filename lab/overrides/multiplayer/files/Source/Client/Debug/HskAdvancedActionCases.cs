using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Multiplayer.Client.Util;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> AdvancedActionCases()
        {
            yield return ("mp-royalty-permit-account", run => run.RoyalPermitAccount());
            yield return ("mp-royalty-renounce-title", run => run.RenounceTitle());
            yield return ("mp-monument-place-blueprints", run => run.MonumentBlueprints(cancel: false));
            yield return ("mp-monument-cancel-marker", run => run.MonumentBlueprints(cancel: true));
            yield return ("mp-target-monolith-investigate", run => run.TargetMonolith());
            yield return ("mp-target-anomaly-interact", run => run.TargetDevice<CompInteractable>("etching", JobDefOf.InteractThing));
            yield return ("mp-target-anomaly-analyze", run => run.TargetDevice<CompAnalyzable>("sample", JobDefOf.AnalyzeItem));
            yield return ("mp-target-labyrinth-door", run => run.TargetDevice<CompLabyrinthDoor>("door", JobDefOf.InteractThing));
            yield return ("mp-target-use-neuroformer", run => run.TargetNeuroformer());
            yield return ("mp-target-ability-work-drive", run => run.TargetAbility("WorkDrive", typeof(Verb_CastAbility), self: false));
            yield return ("mp-target-psycast-invisibility", run => run.TargetAbility("Invisibility", typeof(Verb_CastPsycast), self: true));
            yield return ("mp-target-apparel-jump", run => run.TargetJump());
            foreach (var scenario in RoyalAidCases()) yield return scenario;
            foreach (var scenario in StyleCommandCases()) yield return scenario;
            foreach (var scenario in ShuttleCommandCases()) yield return scenario;
            yield return ("mp-transport-pod-build-and-launch", run => run.BuildAndLaunchPod());
            yield return ("mp-bestowing-open-start-leave-and-cancel", run => run.BestowingCeremony());
            foreach (var scenario in TargetOrderCases()) yield return scenario;
        }

        private Thing AdvancedFixture(string key) => DeviceFixture("advanced-" + key);

        private Prepared RoyalPermitAccount()
        {
            if (AdvancedFixture("noble") is not Pawn { Spawned: true, royalty: { } tracker } pawn || Faction.OfEmpire is not { } empire ||
                DefDatabase<RoyalTitlePermitDef>.GetNamedSilentFail("SteelDrop") is not { } permit ||
                tracker.GetCurrentTitle(empire) is not { } title || tracker.HasPermit(permit, empire) || tracker.GetFavor(empire) < 2)
                return Prepared.Skip("no-title-permit-and-favor");

            int initialFavor = tracker.GetFavor(empire);
            var add = Command(typeof(Pawn_RoyaltyTracker), nameof(Pawn_RoyaltyTracker.AddPermit));
            var refund = Command(typeof(Pawn_RoyaltyTracker), nameof(Pawn_RoyaltyTracker.RefundPermits));
            var reset = Command(typeof(Pawn_RoyaltyTracker), nameof(Pawn_RoyaltyTracker.ResetPermitsAndPoints));
            string State() => $"{tracker.PermitsFromFaction(empire).Count(entry => entry.Permit == permit)}/{tracker.GetFavor(empire)}/{tracker.GetCurrentTitle(empire)?.defName}";
            Step Add(int peer, int favor) => InvokeStep(peer, tracker, add, () => new object[] { permit, empire }, State,
                $"1/{favor}/{title.defName}");
            return new Prepared(new Queue<Step>(new[]
            {
                Add(1, initialFavor),
                Add(0, initialFavor),
                InvokeStep(1, tracker, refund, () => new object[] { 2, empire }, State, $"0/{initialFavor - 2}/{title.defName}"),
                Add(0, initialFavor - 2),
                InvokeStep(1, tracker, reset, () => new object[] { empire, title }, State, $"0/{initialFavor - 2}/{title.defName}"),
            }), pawn.thingIDNumber);
        }

        private Prepared RenounceTitle()
        {
            if (AdvancedFixture("noble") is not Pawn { Spawned: true, royalty: { } tracker } pawn || Faction.OfEmpire is not { } empire ||
                tracker.GetCurrentTitle(empire) == null)
                return Prepared.Skip("no-title-to-renounce");
            var command = Command(typeof(Pawn_RoyaltyTracker), nameof(Pawn_RoyaltyTracker.SetTitle));
            return SingleDeviceStep(pawn, InvokeStep(1, tracker, command, () => new object[] { empire, null, false, false, false },
                () => (tracker.GetCurrentTitle(empire) == null && tracker.GetFavor(empire) == 0).ToString(), "True"));
        }

        private Prepared MonumentBlueprints(bool cancel)
        {
            var key = cancel ? "monument-cancel" : "monument-build";
            if (AdvancedFixture(key) is not MonumentMarker { Spawned: true } marker)
                return Prepared.Skip("no-monument-marker");

            var builds = marker.sketch.Buildables.ToArray();
            if (builds.Length != 3 || builds.Any(entity => BuildCopyCommandUtility.FindAllowedDesignator(entity.Buildable) == null))
                return Prepared.Skip("monument-designator-unavailable");
            var origin = marker.Position;
            Blueprint BlueprintAt(SketchBuildable entity) => (origin + entity.pos).GetThingList(map).OfType<Blueprint>()
                .FirstOrDefault(blueprint => blueprint.def.entityDefToBuild == entity.Buildable);
            string State() => string.Concat(builds.Select(entity => BlueprintAt(entity) != null ? "1" : "0"));
            colonyCleanup.Add((() => builds.Any(entity => BlueprintAt(entity) != null), () =>
            {
                foreach (var entity in builds) BlueprintAt(entity)?.Destroy(DestroyMode.Cancel);
            }));
            var place = Command(typeof(MonumentMarker), "PlaceAllBlueprints");
            var steps = new Queue<Step>();
            if (!cancel)
            {
                var similar = Command(typeof(MonumentMarker), "PlaceBlueprintsSimilarTo");
                var same = string.Concat(builds.Select(entity => entity.Buildable == builds[0].Buildable ? "1" : "0"));
                steps.Enqueue(InvokeStep(1, marker, similar, () => new object[] { builds[0], ThingDefOf.WoodLog }, State, same));
            }
            steps.Enqueue(InvokeStep(0, marker, place, () => new object[] { ThingDefOf.WoodLog }, State, "111"));
            if (cancel)
            {
                var command = RegisteredLambda(typeof(MonumentMarker), nameof(MonumentMarker.GetGizmos), 1);
                MinifiedThing Package() => map.listerThings.ThingsOfDef(ThingDefOf.MinifiedThing).OfType<MinifiedThing>()
                    .FirstOrDefault(item => ReferenceEquals(item.InnerThing, marker));
                colonyCleanup.Add((() => Package() != null, () => Package()?.Destroy(DestroyMode.Vanish)));
                steps.Enqueue(new Step(players[1], marker, command, () => () =>
                {
                    var gizmo = marker.GetGizmos().OfType<Command_Action>().Single(action =>
                        action.defaultLabel == "CommandCancelMonumentMarker".Translate().ToString());
                    DriveWindow<Dialog_MessageBox>(gizmo.action, dialog =>
                    {
                        if (dialog.buttonAAction?.Method != command) throw new InvalidOperationException("Unexpected monument cancel callback.");
                        dialog.buttonAAction();
                    });
                }, () =>
                {
                    var package = Package();
                    if (package != null) fixtures.ExtraIds.Add(package.thingIDNumber);
                    return (!marker.Spawned && package != null && State() == "000").ToString();
                }, "True"));
            }
            return new Prepared(steps, marker.thingIDNumber);
        }

        private Prepared TargetMonolith()
        {
            if (!ModsConfig.AnomalyActive || DefDatabase<ThingDef>.GetNamedSilentFail("VoidMonolith") is not { } def ||
                map.listerThings.ThingsOfDef(def).OfType<Building_VoidMonolith>().FirstOrDefault() is not { } monolith ||
                Find.Anomaly.Level != 0)
                return Prepared.Skip("no-inactive-void-monolith");
            var letter = monolith.TryGetComp<CompProximityLetter>();
            bool sent = letter?.letterSent == true;
            if (letter != null)
                colonyCleanup.Add((() => letter.letterSent != sent, () => letter.letterSent = sent));
            return TargetWorkerOrder(monolith, monolith, typeof(Building_VoidMonolith), JobDefOf.InvestigateMonolith);
        }

        private Prepared TargetDevice<T>(string key, JobDef job) where T : ThingComp, ITargetingSource
        {
            if (AdvancedFixture(key) is not ThingWithComps { Spawned: true } thing || thing.GetComp<T>() is not { } comp)
                return Prepared.Skip("no-targetable-device-" + key);
            return TargetWorkerOrder(thing, comp, typeof(T), job);
        }

        private Prepared TargetNeuroformer()
        {
            if (AdvancedFixture("neuroformer") is not ThingWithComps { Spawned: true } item || item.GetComp<CompUsable>() is not { } usable ||
                AdvancedFixture("noble") is not Pawn { Spawned: true } noble)
                return Prepared.Skip("no-neuroformer-and-user");
            return TargetWorkerOrder(item, usable, typeof(CompUsable), usable.Props.useJob, noble);
        }

        private Prepared TargetWorkerOrder(Thing owner, ITargetingSource source, Type type, JobDef job, Pawn worker = null)
        {
            worker ??= AdvancedFixture("worker") as Pawn;
            if (worker is not { Spawned: true, Downed: false } || job == null || !source.ValidateTarget(new LocalTargetInfo(worker), false))
                return Prepared.Skip("worker-cannot-target-" + owner.def.defName);
            var order = Command(type, nameof(ITargetingSource.OrderForceTarget));
            bool Ordered() => worker.jobs.AllJobs().Any(current => current.def == job && current.targetA.Thing == owner);
            return WithAdvancedJobCleanup(owner, InvokeStep(1, source, order,
                () => new object[] { new LocalTargetInfo(worker) }, () => Ordered().ToString(), "True"));
        }

        private Prepared TargetAbility(string defName, Type type, bool self)
        {
            if (AdvancedFixture("worker") is not Pawn { Spawned: true, Downed: false } worker ||
                worker.abilities?.abilities.FirstOrDefault(candidate => candidate.def.defName == defName) is not { verb: Verb_CastAbility verb } ability ||
                AccessTools.Method(verb.GetType(), nameof(ITargetingSource.OrderForceTarget)).DeclaringType != type ||
                (self ? worker : AdvancedFixture("recipient") as Pawn) is not { Spawned: true } recipient)
                return Prepared.Skip("no-ability-and-target-" + defName);
            if (!ability.CanQueueCast)
            {
                var reason = $"ability-cannot-queue-{defName}:can-cast={ability.CanCast}";
                if (ability is Psycast && worker.psychicEntropy is { } heat)
                    reason += FormattableString.Invariant(
                        $":link={worker.GetPsylinkLevel()}/{ability.def.level},heat={heat.EntropyValue}/{heat.MaxEntropy},gain={ability.def.EntropyGain},overflow={heat.WouldOverflowEntropy(ability.def.EntropyGain)},focus={heat.CurrentPsyfocus}/{ability.def.PsyfocusCost},cooldown={ability.CooldownTicksRemaining}");
                return Prepared.Skip(reason);
            }
            bool Valid(Pawn candidate) => candidate is { Spawned: true } && candidate.Map == map &&
                verb.IsApplicableTo(candidate) && verb.ValidateTarget(candidate, false);
            var eligible = HskPsycastFixture.SelectTarget(recipient, self ? AdvancedFixture("recipient") as Pawn : null, Valid);
            if (eligible == null) return Prepared.Skip("ability-target-invalid-" + defName);
            var target = new LocalTargetInfo(eligible);
            var command = Command(type, nameof(ITargetingSource.OrderForceTarget));
            return WithAdvancedJobCleanup(worker, InvokeStep(0, verb, command, () => new object[] { target },
                () => worker.jobs.AllJobs().Any(job => job.verbToUse == verb && job.targetA == target).ToString(), "True"));
        }

        private Prepared TargetJump()
        {
            if (AdvancedFixture("worker") is not Pawn { Spawned: true, Downed: false } worker ||
                AdvancedFixture("jump-pack")?.TryGetComp<CompApparelVerbOwner>()?.AllVerbs.OfType<Verb_Jump>().FirstOrDefault() is not { } verb)
                return Prepared.Skip("no-equipped-jump-pack");
            return OrderJumpVerb(worker, verb, typeof(Verb_Jump), 9f);
        }

        private Prepared WithAdvancedJobCleanup(Thing owner, Step action) => new(new Queue<Step>(new[]
        {
            action,
            SessionFixtureStep(SessionFixtureAction.ClearAdvancedActionJobs, () =>
                new[] { AdvancedFixture("worker"), AdvancedFixture("noble") }.OfType<Pawn>()
                    .All(worker => !worker.jobs.AllJobs().Any()).ToString(), "True"),
        }), owner.thingIDNumber);
    }
}
