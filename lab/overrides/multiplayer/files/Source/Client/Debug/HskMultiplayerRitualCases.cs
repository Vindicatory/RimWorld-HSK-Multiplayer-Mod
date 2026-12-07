using System;
using System.Collections.Generic;
using System.Linq;
using Multiplayer.Client.Persistent;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private static void SetRitualFixture(HskFullGameplay fixtures, Map map, SessionFixtureAction action)
    {
        var sessions = map.MpComp().sessionManager;
        switch (action)
        {
            case SessionFixtureAction.ClearPortal:
                var portal = (MapPortal)fixtures.ExtraFixtures["mp-dlc-portal"];
                portal.CancelLoad();
                if (portal.def.destroyable)
                    portal.Destroy(DestroyMode.Vanish);
                else if (portal.Spawned)
                    portal.DeSpawn();
                break;
            case SessionFixtureAction.OpenRitual:
                fixtures.TestRitualAccepted = false;
                sessions.AddSession(new RitualSession(map, new RitualData
                {
                    assignments = new MpRitualAssignments(),
                    action = _ => fixtures.TestRitualAccepted = true,
                }));
                break;
            case SessionFixtureAction.OpenRoleTestRitual:
                OpenRoleTestRitual(fixtures, map);
                break;
            case SessionFixtureAction.AssignPsychicInvoker:
                var psychic = sessions.GetFirstOfType<PsychicRitualSession>();
                var caster = (Pawn)fixtures.ExtraFixtures["mp-dlc-caster"];
                var invoker = psychic.assignments.RoleAssignments.Keys.First(role => role.defName == "Invoker");
                psychic.assignments.TryAssign(caster, invoker, out _);
                break;
            case SessionFixtureAction.ClearPsychicRitual:
                if (fixtures.ExtraFixtures.GetValueOrDefault("mp-dlc-caster") is Pawn pawn &&
                    pawn.GetLord() is { LordJob: LordJob_PsychicRitual job } lord)
                {
                    map.lordManager.RemoveLord(lord);
                    Find.PsychicRitualManager.ClearCooldown(job.def);
                }
                break;
        }
    }

    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> RitualCases()
        {
            yield return ("mp-map-portal-loading", run => run.MapPortalLoading());
            yield return ("mp-ritual-session", run => run.StandardRitual());
            yield return ("mp-ritual-role-assignment", run => run.StandardRitualAssignments());
            yield return ("mp-psychic-ritual-role-assignment", run => run.PsychicRitualAssignments());
            yield return ("mp-psychic-ritual-leave-and-cancel", run => run.LeaveAndCancelPsychicRitual());
            yield return ("mp-psychic-ritual-session", run => run.PsychicRitual());
            foreach (var scenario in IdeologyRitualCommandCases()) yield return scenario;
        }

        private Prepared MapPortalLoading()
        {
            if (OrderFixture("mp-dlc-portal") is not MapPortal { Spawned: true } portal ||
                OrderFixture("mp-dlc-caster") is not Pawn { Spawned: true } pawn)
                return Prepared.Skip("no-portal-and-passenger");
            if (!portal.IsEnterable(out _))
                return Prepared.Skip("portal-not-enterable");
            var sessions = map.MpComp().sessionManager;
            MapPortalSession Current() => sessions.AllSessions.OfType<MapPortalSession>().FirstOrDefault(value => value.portal == portal);
            if (Current() != null) return Prepared.Skip("existing-portal-session");
            colonyCleanup.Add((() => portal.Spawned, () => SetRitualFixture(fixtures, map, SessionFixtureAction.ClearPortal)));
            MapPortalSession session = null;
            Transferable Passenger() => session.GetTransferableByThingId(pawn.thingIDNumber);
            Step Open(int actor) => InvokeStep(actor, null, Command(typeof(MapPortalSession), "CreateSession"),
                () => new object[] { portal }, () => {
                    session = Current();
                    return (session != null && Passenger() != null).ToString();
                }, "True");
            System.Reflection.MethodInfo PortalMethod(string member) => Command(typeof(MapPortalSession), member);
            return new Prepared(new Queue<Step>(new[]
            {
                Open(0),
                TransferSelection(1, () => session, Passenger, 1),
                SessionEdit(0, PortalMethod(nameof(MapPortalSession.Reset)), () => session,
                    () => Passenger().CountToTransfer.ToString(), "0"),
                SessionEdit(1, PortalMethod(nameof(MapPortalSession.Remove)), () => session,
                    () => (Current() == null && !portal.LoadInProgress).ToString(), "True"),
                Open(0),
                TransferSelection(1, () => session, Passenger, 1),
                SessionEdit(0, PortalMethod(nameof(MapPortalSession.TryAccept)), () => session,
                    () => (Current() == null && portal.leftToLoad.Any(item => item.things.Contains(pawn) && item.CountToTransfer == 1)).ToString(), "True"),
                InvokeStep(1, portal, Command(typeof(MapPortal), nameof(MapPortal.CancelLoad)), () => Array.Empty<object>(),
                    () => (!portal.LoadInProgress && portal.leftToLoad.NullOrEmpty() && !portal.GetDirectlyHeldThings().Contains(pawn)).ToString(),
                    "True"),
                SessionFixtureStep(SessionFixtureAction.ClearPortal, () => (!portal.Spawned).ToString(), "True"),
            }), portal.thingIDNumber);
        }

        private Prepared StandardRitual()
        {
            if (!ModsConfig.IdeologyActive) return Prepared.Skip("ideology-unavailable");
            var sessions = map.MpComp().sessionManager;
            RitualSession Current() => sessions.GetFirstOfType<RitualSession>();
            if (Current() != null) return Prepared.Skip("existing-ritual-session");
            RitualSession session = null;
            Step Open() => SessionFixtureStep(SessionFixtureAction.OpenRitual,
                () => ((session = Current()) != null && !fixtures.TestRitualAccepted).ToString(), "True");
            return new Prepared(new Queue<Step>(new[]
            {
                Open(),
                SessionEdit(1, Command(typeof(RitualSession), nameof(RitualSession.Remove)), () => session,
                    () => (Current() == null && !fixtures.TestRitualAccepted).ToString(), "True"),
                Open(),
                SessionEdit(0, Command(typeof(RitualSession), nameof(RitualSession.Start)), () => session,
                    () => (Current() == null && fixtures.TestRitualAccepted).ToString(), "True"),
            }), -1);
        }

        private Prepared PsychicRitual()
        {
            if (OrderFixture("mp-dlc-psychic-spot") is not { Spawned: true } spot ||
                OrderFixture("mp-dlc-caster") is not Pawn { Spawned: true } pawn ||
                DefDatabase<PsychicRitualDef>.GetNamedSilentFail("SummonAnimals") is not PsychicRitualDef_InvocationCircle ritual)
                return Prepared.Skip("no-invocation-circle-fixture");
            var sessions = map.MpComp().sessionManager;
            PsychicRitualSession Current() => sessions.GetFirstOfType<PsychicRitualSession>();
            if (Current() != null || pawn.GetLord() != null) return Prepared.Skip("existing-psychic-ritual");
            PsychicRitualSession session = null;
            Step Open(int actor) => InvokeStep(actor, null, Command(typeof(PsychicRitualSession), nameof(PsychicRitualSession.CreateSession)),
                () => new object[] { ritual, spot }, () => {
                    session = Current();
                    return (session?.ritual == ritual && session.map == map).ToString();
                }, "True");
            return new Prepared(new Queue<Step>(new[]
            {
                Open(0),
                SessionEdit(1, Command(typeof(PsychicRitualSession), nameof(PsychicRitualSession.Remove)), () => session,
                    () => (Current() == null).ToString(), "True"),
                Open(1),
                SessionFixtureStep(SessionFixtureAction.AssignPsychicInvoker,
                    () => (session.assignments.RoleForPawn(pawn)?.defName == "Invoker").ToString(), "True"),
                SessionEdit(1, Command(typeof(PsychicRitualSession), nameof(PsychicRitualSession.Start)), () => session,
                    () => (Current() == null && pawn.GetLord() != null).ToString(), "True"),
                SessionFixtureStep(SessionFixtureAction.ClearPsychicRitual, () => (pawn.GetLord() == null &&
                    Find.PsychicRitualManager.GetAvailableTick(ritual) == Find.TickManager.TicksGame).ToString(), "True"),
            }), spot.thingIDNumber);
        }

        private Prepared LeaveAndCancelPsychicRitual()
        {
            if (OrderFixture("mp-dlc-psychic-spot") is not { Spawned: true } spot ||
                OrderFixture(TestRitualCaster) is not Pawn { Spawned: true, Downed: false } invoker ||
                OrderFixture(TestRitualPartner) is not Pawn { Spawned: true, Downed: false } chanter ||
                DefDatabase<PsychicRitualDef>.GetNamedSilentFail("SummonAnimals") is not PsychicRitualDef_InvocationCircle def)
                return Prepared.Skip("no-psychic-ritual-with-two-pawns");
            var sessions = map.MpComp().sessionManager;
            PsychicRitualSession Session() => sessions.GetFirstOfType<PsychicRitualSession>();
            if (Session() != null || invoker.GetLord() != null || chanter.GetLord() != null ||
                !Find.PsychicRitualManager.CanInvoke(def, map).Accepted)
                return Prepared.Skip("existing-psychic-ritual-or-cooldown");
            var target = new TargetInfo(spot);
            if (!def.ChanterRole.PawnCanDo(PsychicRitualRoleDef.Context.Dialog_BeginPsychicRitual, chanter, target,
                out PsychicRitualRoleDef.Reason unavailable))
                return Prepared.Skip($"chanter-unavailable:{unavailable.ToPlayerReadable()}");
            PsychicRitual Active() => (invoker.GetLord()?.CurLordToil as LordToil_PsychicRitual)?.RitualData.psychicRitual;
            var leave = Command(typeof(PsychicRitual), nameof(Verse.AI.Group.PsychicRitual.LeavePsychicRitual));
            var cancel = Command(typeof(PsychicRitual), nameof(Verse.AI.Group.PsychicRitual.CancelPsychicRitual));
            var observe = Command(typeof(PsychicRitualRoleAssignments), nameof(PsychicRitualRoleAssignments.TryAssignSpectate));
            var reason = (TaggedString)"Quicktest ended the ritual";
            PsychicRitualSession opened = null;
            PsychicRitual running = null;
            colonyCleanup.Add((() => Active()?.def == def, () => Active().CancelPsychicRitual(reason)));
            Step ReplayRitual(int peer, System.Reflection.MethodInfo entry, Func<object[]> args, Func<bool> changed) =>
                new(players[peer], null, entry, () => () => entry.Invoke(running, args()), () => changed().ToString(), "True",
                    TargetMatches: target => ReferenceEquals(target, running));
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(0, null, Command(typeof(PsychicRitualSession), nameof(PsychicRitualSession.CreateSession)),
                    () => new object[] { def, spot }, () => ((opened = Session())?.ritual == def).ToString(), "True"),
                SessionFixtureStep(SessionFixtureAction.AssignPsychicInvoker,
                    () => (Session().assignments.RoleForPawn(invoker)?.defName == "Invoker").ToString(), "True"),
                new Step(players[1], null, observe, () => () => opened.assignments.TryAssignSpectate(chanter),
                    () => opened.assignments.IsChanter(chanter).ToString(), "True",
                    TargetMatches: value => ReferenceEquals(value, opened.assignments)),
                SessionEdit(0, Command(typeof(PsychicRitualSession), nameof(PsychicRitualSession.Start)), () => opened,
                    () => ((running = Active())?.def == def && chanter.GetLord() == running.lord).ToString(), "True"),
                ReplayRitual(1, leave, () => new object[] { chanter, reason },
                    () => chanter.GetLord() == null && !running.lord.ownedPawns.Contains(chanter) && invoker.GetLord() == running.lord && !running.canceled),
                ReplayRitual(0, cancel, () => new object[] { reason }, () => running.canceled && invoker.GetLord() == null &&
                    Find.PsychicRitualManager.GetAvailableTick(def) == Find.TickManager.TicksGame),
            }), spot.thingIDNumber);
        }
    }
}
