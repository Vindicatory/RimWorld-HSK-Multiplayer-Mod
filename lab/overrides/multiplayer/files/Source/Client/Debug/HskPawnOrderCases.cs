using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Multiplayer.API;
using Multiplayer.Client.Patches;
using Multiplayer.Client.Util;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void StagePawnOrderCarry(Pawn carrier, int passengerId, Building_Bed destination)
    {
        if (!Multiplayer.ExecutingCmds || !HskFullQuicktest.Active || ActiveFixtures is not { } setup ||
            carrier == null || !setup.ExtraIds.Contains(carrier.thingIDNumber)) return;
        if (destination != null && HskReplayCompatibility.CanResetFixtureReservation(
            setup.ExtraIds.Contains(destination.thingIDNumber), destination.Map, carrier.Map))
            destination.Map.reservationManager.ReleaseAllForTarget(destination);
        if (setup.ExtraFixtures.Values.FirstOrDefault(thing => thing.thingIDNumber == passengerId) is Pawn passenger)
            PrepareFixtureCarry(carrier, passenger);
    }

    internal static void PrepareFixtureCarry(Pawn carrier, Pawn passenger)
    {
        if (!carrier.Spawned || carrier.Downed || !carrier.Drafted || carrier.carryTracker.CarriedThing != null ||
            !passenger.Spawned || passenger.Map != carrier.Map) return;
        HskFullGameplay.StopFixtureJob(passenger);
        var cell = passenger.Position;
        var rotation = passenger.Rotation;
        var passengerMap = passenger.Map;
        passenger.DeSpawn();
        if (!carrier.carryTracker.innerContainer.TryAdd(passenger, canMergeWithExistingStacks: false))
            GenSpawn.Spawn(passenger, cell, passengerMap, rotation);
    }

    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> PawnOrderCases()
        {
            yield return ("mp-pawn-menu-goto", run => run.MenuGoto());
            yield return ("mp-pawn-menu-arrest", run => run.BedOrder("soldier", "visitor", "prison-bed", 0, JobDefOf.Arrest, GuestStatus.Prisoner));
            yield return ("mp-pawn-menu-rescue", run => run.BedOrder("worker", "patient", "hospital", 6, JobDefOf.Rescue));
            yield return ("mp-pawn-menu-return-slave", run => run.BedOrder("worker", "slave", "slave-bed", 7, JobDefOf.Rescue, GuestStatus.Slave));
            yield return ("mp-pawn-menu-capture", run => run.BedOrder("worker", "detainee", "prison-bed", 8, JobDefOf.Capture, GuestStatus.Prisoner));
            yield return ("mp-pawn-menu-carry-to-casket", run => run.CasketOrder());
            yield return ("mp-pawn-menu-capture-entity", run => run.EntityOrder(drafted: false));
            yield return ("mp-pawn-menu-reload-apparel", run => run.ReloadApparel());
            yield return ("mp-pawn-menu-carried-to-bed", run => run.CarryOrder("carrier", "passenger", "carry-bed", 3, JobDefOf.TakeDownedPawnToBedDrafted));
            yield return ("mp-pawn-menu-carried-to-prison-bed", run => run.CarryOrder("prison-carrier", "carried-detainee", "prison-bed", 4, JobDefOf.CarryToPrisonerBedDrafted));
            yield return ("mp-pawn-menu-carried-to-platform", run => run.EntityOrder(drafted: true));
            yield return ("mp-pawn-menu-carried-to-casket", run => run.CarryOrder("carrier", "passenger", "casket", 7, JobDefOf.CarryToCryptosleepCasketDrafted));
            yield return ("mp-pawn-menu-medical-bed", run => run.UseMedicalBed());
            yield return ("mp-pawn-drop-carried", run => run.DropCarriedPawn());
            yield return ("mp-pawn-prisoner-exclusive-interaction", run => run.PrisonerInteraction(nonExclusive: false));
            yield return ("mp-pawn-prisoner-secondary-interaction", run => run.PrisonerInteraction(nonExclusive: true));
            yield return ("mp-pawn-host-arrest", run => run.BedOrder("soldier", "visitor", "prison-bed", 0, JobDefOf.Arrest, GuestStatus.Prisoner, peer: 0));
            yield return ("mp-pawn-host-rescue", run => run.BedOrder("worker", "patient", "hospital", 6, JobDefOf.Rescue, peer: 0));
            yield return ("mp-pawn-host-return-slave", run => run.BedOrder("worker", "slave", "slave-bed", 7, JobDefOf.Rescue, GuestStatus.Slave, peer: 0));
            yield return ("mp-pawn-host-capture", run => run.BedOrder("worker", "detainee", "prison-bed", 8, JobDefOf.Capture, GuestStatus.Prisoner, peer: 0));
            yield return ("mp-pawn-host-carry-to-casket", run => run.CasketOrder(peer: 0));
            yield return ("mp-pawn-host-capture-entity", run => run.EntityOrder(drafted: false, peer: 0));
            yield return ("mp-pawn-client-carried-to-bed", run => run.CarryOrder("carrier", "passenger", "carry-bed", 3, JobDefOf.TakeDownedPawnToBedDrafted, peer: 1));
            yield return ("mp-pawn-client-carried-to-prison-bed", run => run.CarryOrder("prison-carrier", "carried-detainee", "prison-bed", 4, JobDefOf.CarryToPrisonerBedDrafted, peer: 1));
            yield return ("mp-pawn-client-carried-to-platform", run => run.EntityOrder(drafted: true, peer: 1));
            yield return ("mp-pawn-client-carried-to-casket", run => run.CarryOrder("carrier", "passenger", "casket", 7, JobDefOf.CarryToCryptosleepCasketDrafted, peer: 1));
            yield return ("mp-pawn-host-drop-carried", run => run.DropCarriedPawn(peer: 0));
            foreach (var scenario in InterfaceOrderCases()) yield return scenario;
            foreach (var scenario in TargetableItemCases()) yield return scenario;
        }

        private Thing PawnOrderFixture(string key) => OrderFixture("mp-pawn-order-" + key);

        private IEnumerable<Thing> ActivePawnOrderFixtures() => fixtures.ExtraFixtures
            .Where(pair => pair.Key.StartsWith("mp-pawn-order-", StringComparison.Ordinal) && !pair.Value.Destroyed)
            .Select(pair => pair.Value);

        internal IEnumerable<Pawn> PawnOrderWorkers() => new[] { "worker", "soldier", "resting", "carrier", "prison-carrier", "entity-carrier", "shuttle-carrier", "targetable-caster" }
            .Select(PawnOrderFixture).OfType<Pawn>().Where(pawn => pawn.Spawned);

        private static MethodInfo RegisteredLambda(Type type, string parent, int ordinal)
        {
            var method = MpMethodUtil.GetLambda(type, parent, lambdaOrdinal: ordinal);
            RequireRegistration(method);
            return method;
        }

        private Prepared MenuGoto()
        {
            if (PawnOrderFixture("soldier") is not Pawn { Spawned: true, Drafted: true } pawn)
                return Prepared.Skip("no-drafted-pawn");
            var cell = GenRadial.RadialCellsAround(pawn.Position, 5f, false).FirstOrFallback(candidate =>
                candidate.InBounds(map) && !candidate.Fogged(map) && candidate.Standable(map) &&
                candidate.GetThingList(map).All(thing => thing is not Pawn && thing is not Building) &&
                pawn.CanReach(candidate, PathEndMode.OnCell, Danger.Deadly), IntVec3.Invalid);
            if (!cell.IsValid) return Prepared.Skip("no-walkable-menu-destination");
            var method = RegisteredLambda(typeof(FloatMenuMakerMap), "GotoLocationOption", 0);
            return MenuJobCase(pawn, MenuJob(1, pawn, cell, method, job => job.def == JobDefOf.Goto && job.targetA.Cell == cell));
        }

        private Prepared BedOrder(string actorKey, string patientKey, string bedKey, int ordinal, JobDef def, GuestStatus? owner = null, int peer = 1)
        {
            if (PawnOrderFixture(actorKey) is not Pawn { Spawned: true } worker ||
                PawnOrderFixture(patientKey) is not Pawn { Spawned: true } patient || PawnOrderFixture(bedKey) is not Building_Bed)
                return Prepared.Skip("no-pawn-and-bed-fixture");
            Building_Bed bed = null;
            var method = RegisteredLambda(typeof(FloatMenuMakerMap), "AddHumanlikeOrders", ordinal);
            return MenuJobCase(worker, new[] { MenuJob(peer, worker, patient.Position, method,
                job => job.def == def && job.targetA.Thing == patient && job.targetB.Thing == bed) },
                afterClearing: () =>
                {
                    bed = RestUtility.FindBedFor(patient, worker, false, false, owner) ?? RestUtility.FindBedFor(patient, worker, false, true, owner);
                    return bed != null;
                });
        }

        private Prepared CasketOrder(int peer = 1)
        {
            if (PawnOrderFixture("worker") is not Pawn { Spawned: true } worker ||
                PawnOrderFixture("patient") is not Pawn { Spawned: true, Downed: true } patient)
                return Prepared.Skip("no-cryptosleep-passenger");
            var casket = Building_CryptosleepCasket.FindCryptosleepCasketFor(patient, worker, ignoreOtherReservations: true);
            if (casket == null) return Prepared.Skip("no-empty-cryptosleep-casket");
            return HumanlikeJob(9, worker, patient, job => job.def == JobDefOf.CarryToCryptosleepCasket &&
                job.targetA.Thing == patient && job.targetB.Thing == casket, peer);
        }

        private Prepared EntityOrder(bool drafted, int? peer = null)
        {
            if (PawnOrderFixture(drafted ? "entity-carrier" : "worker") is not Pawn { Spawned: true } worker ||
                PawnOrderFixture(drafted ? "carried-entity" : "entity") is not Pawn entity ||
                PawnOrderFixture("platform") is not Building_HoldingPlatform { Occupied: false } platform ||
                entity.TryGetComp<CompHoldingPlatformTarget>() is not { CanBeCaptured: true } holding)
                return Prepared.Skip("no-capturable-entity-and-platform");
            if (drafted)
            {
                var method = RegisteredLambda(typeof(FloatMenuMakerMap), "AddDraftedOrders", 5);
                return CarryMenuCase(worker, entity, MenuJob(peer ?? 0, worker, platform.Position, method,
                    job => job.def == JobDefOf.CarryToEntityHolderAlreadyHolding && job.targetA.Thing == platform && job.targetB.Thing == entity));
            }
            return HumanlikeJob(12, worker, entity, job => job.def == JobDefOf.CarryToEntityHolder &&
                job.targetA.Thing is Building_HoldingPlatform { Occupied: false } destination && destination == holding.targetHolder &&
                job.targetB.Thing == entity, peer ?? 1);
        }

        private Prepared ReloadApparel()
        {
            if (PawnOrderFixture("worker") is not Pawn { Spawned: true } worker || PawnOrderFixture("belt") is not Apparel belt ||
                PawnOrderFixture("belt-ammo") is not { Spawned: true } ammo || !worker.apparel.WornApparel.Contains(belt))
                return Prepared.Skip("no-reloadable-apparel-and-matching-ammo");
            return HumanlikeJob(50, worker, ammo, job => job.def.defName == "Reload" && job.targetA.Thing == belt &&
                (job.targetB.Thing == ammo || job.targetQueueB?.Any(target => target.Thing == ammo) == true));
        }

        private Prepared CarryOrder(string actorKey, string passengerKey, string destinationKey, int ordinal, JobDef def, int peer = 0)
        {
            if (PawnOrderFixture(actorKey) is not Pawn { Spawned: true, Drafted: true } actor ||
                PawnOrderFixture(passengerKey) is not Pawn { Dead: false, Downed: true } patient ||
                PawnOrderFixture(destinationKey) is not { Spawned: true } destination)
                return Prepared.Skip("no-carried-pawn-and-destination");
            var method = RegisteredLambda(typeof(FloatMenuMakerMap), "AddDraftedOrders", ordinal);
            return CarryMenuCase(actor, patient, MenuJob(peer, actor, destination.Position, method,
                job => job.def == def && job.targetA.Thing == patient && job.targetB.Thing == destination),
                () => def != JobDefOf.CarryToPrisonerBedDrafted || destination.Position.IsInPrisonCell(map),
                destination as Building_Bed);
        }

        private Prepared UseMedicalBed()
        {
            if (PawnOrderFixture("resting") is not Pawn { Spawned: true, Downed: false } patient ||
                PawnOrderFixture("hospital") is not Building_Bed { Medical: true } bed)
                return Prepared.Skip("no-injured-pawn-and-medical-bed");
            var method = RegisteredLambda(typeof(Building_Bed), nameof(Building_Bed.GetBedRestFloatMenuOption), 0);
            return MenuJobCase(patient, MenuJob(1, patient, bed.Position, method,
                job => job.def == JobDefOf.LayDown && job.targetA.Thing == bed && job.restUntilHealed,
                () => bed.GetBedRestFloatMenuOption(patient)?.action));
        }

        private Prepared DropCarriedPawn(int peer = 1)
        {
            if (PawnOrderFixture("carrier") is not Pawn { Spawned: true, Drafted: true } carrier ||
                PawnOrderFixture("passenger") is not Pawn { Dead: false, Downed: true } passenger)
                return Prepared.Skip("no-carried-pawn");
            var tracker = carrier.carryTracker;
            return CarryMenuCase(carrier, passenger, DeviceGizmo(peer, carrier, tracker, "<GetGizmos>b__22_0", tracker.GetGizmos,
                () => (tracker.CarriedThing == null && passenger.Spawned && passenger.Map == map &&
                    passenger.Position.InHorDistOf(carrier.Position, 3f)).ToString(), "True"));
        }

        private Prepared PrisonerInteraction(bool nonExclusive)
        {
            if (OrderFixture("mp-colony-prisoner") is not Pawn { Spawned: true, IsPrisonerOfColony: true } prisoner)
                return Prepared.Skip("no-colony-prisoner");
            var guest = prisoner.guest;
            var original = guest.ExclusiveInteractionMode;
            var mode = DefDatabase<PrisonerInteractionModeDef>.AllDefsListForReading
                .Where(def => def.isNonExclusiveInteraction == nonExclusive && def != original &&
                    (nonExclusive || def.defName is "Recruit" or "ReduceResistance" or "MaintainOnly"))
                .OrderBy(def => def.defName, StringComparer.Ordinal).FirstOrDefault();
            if (mode == null) return Prepared.Skip("no-compatible-prisoner-interaction");
            var method = Command(typeof(Pawn_GuestTracker), nonExclusive ? nameof(Pawn_GuestTracker.ToggleNonExclusiveInteraction) :
                nameof(Pawn_GuestTracker.SetExclusiveInteraction));
            bool previous = guest.IsInteractionEnabled(mode);
            Step Edit(int peer, bool apply) => InvokeStep(peer, guest, method, () => nonExclusive
                    ? new object[] { mode, apply ? !previous : previous } : new object[] { apply ? mode : original },
                () => (nonExclusive ? (guest.ExclusiveInteractionMode == original && guest.IsInteractionEnabled(mode) == (apply ? !previous : previous)) :
                    guest.ExclusiveInteractionMode == (apply ? mode : original)).ToString(), "True");
            return new Prepared(new Queue<Step>(new[] { Edit(1, true), Edit(0, false) }), prisoner.thingIDNumber);
        }

        private Prepared HumanlikeJob(int ordinal, Pawn worker, Thing clicked, Func<Job, bool> expected, int peer = 1)
        {
            var method = RegisteredLambda(typeof(FloatMenuMakerMap), "AddHumanlikeOrders", ordinal);
            return MenuJobCase(worker, MenuJob(peer, worker, clicked.Position, method, expected));
        }

        private Prepared MenuJobCase(Pawn worker, params Step[] orders)
            => MenuJobCase(worker, orders, null);

        private Prepared MenuJobCase(Pawn worker, Step[] orders, Func<bool> afterClearing)
        {
            colonyCleanup.Add((() => worker.Spawned && worker.jobs.AllJobs().Any(), () => HskFullGameplay.StopFixtureJob(worker)));
            return new Prepared(new Queue<Step>(new[] { SessionFixtureStep(SessionFixtureAction.ClearPawnOrderJobs,
                () => (!PawnOrderWorkers().Any(pawn => pawn.jobs.AllJobs().Any()) && (afterClearing?.Invoke() ?? true)).ToString(), "True") }.Concat(orders)),
                worker.thingIDNumber);
        }

        private Prepared CarryMenuCase(Pawn carrier, Pawn passenger, Step order, Func<bool> destinationReady = null,
            Building_Bed destination = null)
        {
            var returnCell = passenger.PositionHeld;
            colonyCleanup.Add((() => carrier.Spawned && carrier.carryTracker.CarriedThing == passenger,
                () => carrier.carryTracker.TryDropCarriedThing(returnCell.InBounds(map) ? returnCell : carrier.Position,
                    ThingPlaceMode.Near, out _)));
            return MenuJobCase(carrier, InvokeStep(0, null, Command(typeof(HskCommandScenarios), nameof(StagePawnOrderCarry)),
                () => new object[] { carrier, passenger.thingIDNumber, destination },
                () => destinationReady?.Invoke() == false ? "destination-is-not-a-prison-cell" :
                    (carrier.carryTracker.CarriedThing == passenger && !passenger.Spawned).ToString(), "True"), order);
        }

        private Step MenuJob(int peer, Pawn actor, IntVec3 cell, MethodInfo method, Func<Job, bool> expected, Func<Action> control = null)
        {
            Job Match() => actor.jobs.AllJobs().FirstOrDefault(expected);
            return new Step(players[peer], null, method, () => () => UsingSelection(actor, () =>
            {
                var previous = MouseCellPatch.result;
                MouseCellPatch.result = cell;
                try
                {
                    var action = control != null ? control() : FloatMenuMakerMap.ChoicesAtFor(cell.ToVector3Shifted(), actor)
                        .Select(option => option.action).SingleOrDefault(candidate => candidate?.Method == method);
                    if (action?.Method != method)
                    {
                        var carried = actor.carryTracker.CarriedThing as Pawn;
                        var bed = cell.GetThingList(map).OfType<Building_Bed>().FirstOrDefault();
                        string bedInfo = carried == null || bed == null ? "" :
                            $" carried={carried.thingIDNumber} capturable={carried.CanBeCaptured()} owner={bed.ForOwnerType}" +
                            $" prisonCell={bed.Position.IsInPrisonCell(map)} usable={RestUtility.CanUseBedNow(bed, carried, false, true, GuestStatus.Prisoner)}" +
                            $" validPrisonBed={RestUtility.IsValidBedFor(bed, carried, actor, false, true, true, GuestStatus.Prisoner)}" +
                            $" reachable={actor.CanReach(bed, PathEndMode.ClosestTouch, Danger.Deadly)}";
                        throw new InvalidOperationException($"No enabled native option for {method.Name} at {cell}.{bedInfo}");
                    }
                    action();
                }
                finally
                {
                    MouseCellPatch.result = previous;
                }
            }), () => (Match() != null).ToString(), "True", Details: () =>
            {
                var job = Match();
                if (job == null)
                {
                    var orders = actor.jobs.AllJobs().Take(4).Select(j =>
                        $"{j.def.defName}#{j.loadID}(a={j.targetA},b={j.targetB})");
                    return $"pawn={actor.thingIDNumber}:no-matching-job:cell={cell}:jobs=[{string.Join(",", orders)}]";
                }
                return $"pawn={actor.thingIDNumber}:job={job.loadID}:{job.def.defName}:a={job.targetA}:b={job.targetB}";
            }, TargetMatches: target => target?.GetType() == method.DeclaringType);
        }
    }
}
