using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Multiplayer.Client.Persistent;
using Multiplayer.Client.Util;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private const string TestRitualRole = "quicktest-officiant";
    private const string TestRitualCaster = "mp-dlc-caster";
    private const string TestRitualPartner = "mp-dlc-partner";

    private static void OpenRoleTestRitual(HskFullGameplay fixtures, Map map)
    {
        var target = new TargetInfo(fixtures.ExtraFixtures["mp-dlc-ritual-spot"]);
        var assignments = new MpRitualAssignments { ritualTarget = target };
        assignments.Setup(new List<Pawn>
        {
            (Pawn)fixtures.ExtraFixtures[TestRitualCaster],
            (Pawn)fixtures.ExtraFixtures[TestRitualPartner],
        }, new List<Pawn>());
        assignments.allRoles.Add(new RitualRoleColonist { id = TestRitualRole, label = "Quicktest officiant", maxCount = 1 });
        map.MpComp().sessionManager.AddSession(new RitualSession(map, new RitualData { assignments = assignments, target = target }));
    }

    private sealed partial class Run
    {
        private Prepared StandardRitualAssignments()
        {
            if (!ModsConfig.IdeologyActive || OrderFixture("mp-dlc-ritual-spot") is not { Spawned: true } spot ||
                OrderFixture(TestRitualCaster) is not Pawn { Spawned: true, Downed: false } first ||
                OrderFixture(TestRitualPartner) is not Pawn { Spawned: true, Downed: false } second)
                return Prepared.Skip("no-ritual-role-fixture");
            RitualSession Session() => map.MpComp().sessionManager.GetFirstOfType<RitualSession>();
            if (Session() != null) return Prepared.Skip("existing-ritual-session");
            RitualSession opened = null;
            MpRitualAssignments State() => opened.data.assignments;
            var steps = new Queue<Step>();
            steps.Enqueue(SessionFixtureStep(SessionFixtureAction.OpenRoleTestRitual,
                () => ((opened = Session())?.data.assignments.RoleGroups().Single().Key == TestRitualRole).ToString(), "True"));
            var roleEdits = RitualRoleEdits<RitualRole, PawnRitualRoleSelectionWidget>(
                typeof(RitualRoleAssignments), first, second, State,
                () => new PawnRitualRoleSelectionWidget(State(), null, opened.data.target, null),
                widget => widget.ritualAssignments, role => role.id == TestRitualRole,
                pawn => State().PawnSpectating(pawn), pawn => State().RoleForPawn(pawn) == null);
            foreach (var step in roleEdits) steps.Enqueue(step);
            steps.Enqueue(SessionEdit(0, Command(typeof(RitualSession), nameof(RitualSession.Remove)),
                () => opened, () => (Session() == null).ToString(), "True"));
            return new Prepared(steps, spot.thingIDNumber);
        }

        private Prepared PsychicRitualAssignments()
        {
            if (OrderFixture("mp-dlc-psychic-spot") is not { Spawned: true } spot ||
                OrderFixture(TestRitualCaster) is not Pawn { Spawned: true, Downed: false } first ||
                OrderFixture(TestRitualPartner) is not Pawn { Spawned: true, Downed: false } second ||
                DefDatabase<PsychicRitualDef>.GetNamedSilentFail("SummonAnimals") is not PsychicRitualDef_InvocationCircle ritual)
                return Prepared.Skip("no-psychic-ritual-role-fixture");
            PsychicRitualSession Session() => map.MpComp().sessionManager.GetFirstOfType<PsychicRitualSession>();
            if (Session() != null || first.GetLord() != null || second.GetLord() != null)
                return Prepared.Skip("existing-psychic-ritual");
            PsychicRitualSession opened = null;
            PsychicRitualRoleAssignments State() => opened.assignments;
            var steps = new Queue<Step>();
            steps.Enqueue(InvokeStep(0, null, Command(typeof(PsychicRitualSession), nameof(PsychicRitualSession.CreateSession)),
                () => new object[] { ritual, spot }, () => ((opened = Session())?.ritual == ritual).ToString(), "True"));
            var roleEdits = RitualRoleEdits<PsychicRitualRoleDef, PawnPsychicRitualRoleSelectionWidget>(
                typeof(PsychicRitualRoleAssignments), first, second, State,
                () => new PawnPsychicRitualRoleSelectionWidget(ritual, opened.candidatePool, State()),
                widget => widget.psychicRitualAssignments, role => role.defName == "Invoker",
                pawn => State().IsChanter(pawn), pawn => State().RoleForPawn(pawn) == null);
            foreach (var step in roleEdits) steps.Enqueue(step);
            steps.Enqueue(SessionEdit(0, Command(typeof(PsychicRitualSession), nameof(PsychicRitualSession.Remove)),
                () => opened, () => (Session() == null).ToString(), "True"));
            return new Prepared(steps, spot.thingIDNumber);
        }

        private IEnumerable<Step> RitualRoleEdits<TRole, TWidget>(Type assignmentType, Pawn first, Pawn second,
            Func<ILordJobAssignmentsManager<TRole>> state, Func<TWidget> widget, Func<TWidget, ILordJobAssignmentsManager<TRole>> widgetState,
            Func<TRole, bool> testRole, Func<Pawn, bool> isObserver, Func<Pawn, bool> hasNoRole)
            where TRole : class, ILordJobRole
            where TWidget : PawnRoleSelectionWidgetBase<TRole>
        {
            IGrouping<string, TRole> RoleGroup() => state().RoleGroups().Single(group => group.Any(testRole));
            bool IsAssigned(Pawn pawn) => state().RoleForPawn(pawn) is { } role && testRole(role);
            Step Invoke(int actor, MethodInfo method, Func<object> target, Func<object[]> arguments, Func<bool> changed,
                Func<object, bool> matches) => new(players[actor], null, method,
                () => () => method.Invoke(target(), arguments()), () => changed().ToString(), "True", TargetMatches: matches);
            bool AssignmentsMatch(object target) => ReferenceEquals(state(), target);
            bool WidgetMatches(object target) => target is TWidget current && ReferenceEquals(widgetState(current), state());
            var widgetBase = typeof(PawnRoleSelectionWidgetBase<TRole>);
            MethodInfo Click(int ordinal) => Command(widgetBase, MpMethodUtil.GetLambda(
                widgetBase, "DrawPawnListInternal", lambdaOrdinal: ordinal).Name);

            yield return Invoke(1, Command(assignmentType, nameof(ILordJobAssignmentsManager<TRole>.TryAssignSpectate)),
                () => state(), () => new object[] { first, null }, () => isObserver(first), AssignmentsMatch);
            yield return Invoke(0, Command(widgetBase, "TryAssign"), () => widget(),
                () => new object[] { first, RoleGroup(), true, null, false, false },
                () => IsAssigned(first) && !isObserver(first), WidgetMatches);
            yield return Invoke(1, Command(widgetBase, "TryAssignReplace"), () => widget(),
                () => new object[] { second, RoleGroup(), first },
                () => IsAssigned(second) && !IsAssigned(first), WidgetMatches);
            yield return Invoke(0, Command(assignmentType, nameof(ILordJobAssignmentsManager<TRole>.RemoveParticipant)),
                () => state(), () => new object[] { second }, () => hasNoRole(second) && !isObserver(second), AssignmentsMatch);
            yield return Invoke(1, Click(2), () => widget(), () => new object[] { second },
                () => isObserver(second) && !IsAssigned(second), WidgetMatches);
            yield return Invoke(0, Command(widgetBase, "TryAssign"), () => widget(),
                () => new object[] { second, RoleGroup(), true, null, false, false },
                () => IsAssigned(second) && !isObserver(second), WidgetMatches);
            yield return Invoke(1, Click(7), () => widget(), () => new object[] { second },
                () => isObserver(second) && !IsAssigned(second), WidgetMatches);
            yield return Invoke(0, Command(widgetBase, "TryAssignAnyRole"), () => widget(), () => new object[] { second },
                () => !hasNoRole(second) && !isObserver(second), WidgetMatches);
        }
    }
}
