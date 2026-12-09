using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using Multiplayer.Client.Persistent;
using Multiplayer.Client.Util;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private const string RevisedIdeoName = "Quicktest reformed ideology";

    private enum FestivalAction { Create, LimitGuests, Remove }

    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void SetFestivalFixture(FestivalAction action)
    {
        if (!Multiplayer.ExecutingCmds || !HskFullQuicktest.Active || ActiveFixtures is not { } fixtures ||
            Multiplayer.MapContext is not { } map) return;
        switch (action)
        {
            case FestivalAction.Create:
                var def = DefDatabase<PreceptDef>.GetNamed("Festival");
                var pattern = DefDatabase<RitualPatternDef>.GetNamed("CelebrationPartyChat");
                var festival = (Precept_Ritual)PreceptMaker.MakePrecept(def);
                Faction.OfPlayer.ideos.PrimaryIdeo.AddPrecept(festival, init: true, fillWith: pattern);
                fixtures.FestivalTest = festival;
                fixtures.FestivalHostIdentity = null;
                fixtures.FestivalPeersAgree = false;
                LogFestivalIdentity("created", festival);
                break;
            case FestivalAction.LimitGuests:
                var session = map.MpComp().sessionManager.GetFirstOfType<RitualSession>();
                var assignments = session.data.assignments;
                var first = (Pawn)fixtures.ExtraFixtures[TestRitualCaster];
                var second = (Pawn)fixtures.ExtraFixtures[TestRitualPartner];
                foreach (var pawn in assignments.Participants.Where(pawn => pawn != first && pawn != second).ToArray())
                    assignments.RemoveParticipant(pawn);
                if (!assignments.PawnParticipating(first)) assignments.TryAssignSpectate(first);
                if (!assignments.PawnParticipating(second)) assignments.TryAssignSpectate(second);
                break;
            case FestivalAction.Remove:
                ClearFestivalFixture(fixtures, map);
                break;
        }
    }

    private static string RegisteredFestivalIdentity(Precept ritual)
    {
        if (ritual?.ideo == null) return "";
        var owner = ritual.ideo;
        var registeredOwner = Find.IdeoManager.IdeosListForReading.FirstOrDefault(i => i.id == owner.id);
        return ReferenceEquals(ritual, registeredOwner?.PreceptsListForReading.FirstOrDefault(p => p.Id == ritual.Id))
            ? FormattableString.Invariant($"{owner.id}/{ritual.Id}/{ritual.randomSeed}/{ritual.def.defName}") : "";
    }

    private static void LogFestivalIdentity(string stage, Precept ritual) =>
        MpLog.Log($"HSK_RITUAL_TARGET stage={stage} owner={ritual?.ideo?.id} precept={ritual?.Id}" +
            $" registered={RegisteredFestivalIdentity(ritual)} fixture={ActiveFixtures?.FestivalTest?.Id}");

    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void CompareFestivalIdentity(bool fromHost, string identity)
    {
        if (!Multiplayer.ExecutingCmds || !HskFullQuicktest.Active || ActiveFixtures is not { } fixtures) return;
        if (fromHost) fixtures.FestivalHostIdentity = identity;
        else
        {
            fixtures.FestivalPeersAgree = !string.IsNullOrEmpty(identity) && identity == fixtures.FestivalHostIdentity;
            if (!fixtures.FestivalPeersAgree)
                MpLog.Warn($"HSK_RITUAL_IDENTITY_MISMATCH host={fixtures.FestivalHostIdentity} client={identity}");
        }
    }

    [HarmonyPatch(typeof(SyncMethod), "ReadTarget")]
    private static class RitualReadTarget
    {
        static void Postfix(SyncMethod __instance, object __result)
        {
            if (HskFullQuicktest.Active && __instance.method.DeclaringType == typeof(Precept_Ritual) &&
                __instance.method.Name == nameof(Precept_Ritual.ShowRitualBeginWindow))
                LogFestivalIdentity("decoded", __result as Precept);
        }
    }

    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void SetFixtureIdeologyRole(Pawn pawn, Precept_Role role, bool assign)
    {
        if (!Multiplayer.ExecutingCmds || !HskFullQuicktest.Active || ActiveFixtures is not { } fixtures ||
            !fixtures.ExtraIds.Contains(pawn.thingIDNumber)) return;
        if (assign && !role.ChosenPawns().Any()) role.Assign(pawn, addThoughts: false);
        if (!assign && role.ChosenPawns().Contains(pawn)) role.Unassign(pawn, generateThoughts: false);
    }

    internal static void ClearFestivalFixture(HskFullGameplay fixtures, Map map)
    {
        if (fixtures.FestivalTest is not { } festival) return;
        var session = map.MpComp().sessionManager.GetFirstOfType<RitualSession>();
        if (session?.data.ritual == festival) session.Remove();
        foreach (var lord in map.lordManager.lords.Where(lord => lord.LordJob is LordJob_Ritual job && job.ritual == festival).ToArray())
            map.lordManager.RemoveLord(lord);
        festival.ideo.RemovePrecept(festival);
        fixtures.FestivalTest = null;
    }

    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void SetReformFixture(bool create)
    {
        if (!Multiplayer.ExecutingCmds || !HskFullQuicktest.Active || ActiveFixtures is not { } fixtures) return;
        if (!create)
        {
            ClearReformFixture(fixtures);
            return;
        }
        if (fixtures.ReformTest != null) return;
        var ideology = new Ideo { id = Find.UniqueIDsManager.GetNextIdeoID() };
        Faction.OfPlayer.ideos.PrimaryIdeo.CopyTo(ideology);
        ideology.name = "Quicktest reform fixture";
        ideology.initialPlayerIdeo = false;
        ideology.fluid = true;
        ideology.development = new IdeoDevelopmentTracker(ideology);
        ideology.development.TryAddDevelopmentPoints(ideology.development.NextReformationDevelopmentPoints);
        Find.IdeoManager.Add(ideology);
        fixtures.ReformTest = ideology;
        var draft = new Ideo { id = ideology.id };
        ideology.CopyTo(draft);
        draft.name = RevisedIdeoName;
        fixtures.ReformDraft = draft;
    }

    internal static void ClearReformFixture(HskFullGameplay fixtures)
    {
        if (fixtures.ReformTest is not { } ideology) return;
        Find.IdeoManager.Remove(ideology);
        fixtures.ReformTest = null;
        fixtures.ReformDraft = null;
    }

    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> IdeologyRitualCommandCases()
        {
            yield return ("mp-ritual-open-leave-and-cancel", run => run.FestivalLifecycle());
            yield return ("mp-ideo-role-change-menus", run => run.RoleChangeMenus());
            yield return ("mp-ideo-role-assign-without-confirmation", run => run.RoleChangeDirectAssignment());
            yield return ("mp-ideo-reform-draft", run => run.ReformIdeology());
        }

        private RitualSession IdeologyRitualSession() => map.MpComp().sessionManager.GetFirstOfType<RitualSession>();

        private Prepared ReformIdeology()
        {
            if (!ModsConfig.IdeologyActive || fixtures.ReformTest != null || Faction.OfPlayer.ideos?.PrimaryIdeo is not { foundation: not null } primary)
                return Prepared.Skip("no-ideology-to-copy-for-reform");
            var fixture = Command(typeof(HskCommandScenarios), nameof(SetReformFixture));
            var commit = Command(typeof(IdeoDevelopmentUtility), nameof(IdeoDevelopmentUtility.ApplyChangesToIdeo));
            var primaryName = primary.name;
            Ideo ideology = null;
            colonyCleanup.Add((() => fixtures.ReformTest != null, () => ClearReformFixture(fixtures)));
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(0, null, fixture, () => new object[] { true }, () => ((ideology = fixtures.ReformTest) != null &&
                    ideology != primary && ideology.development.CanReformNow).ToString(), "True"),
                new Step(players[1], null, commit, () => () => IdeoDevelopmentUtility.ApplyChangesToIdeo(ideology, fixtures.ReformDraft),
                    () => (ideology.name == RevisedIdeoName && ideology.development.reformCount == 1 && ideology.development.Points == 0 &&
                    Faction.OfPlayer.ideos.PrimaryIdeo == primary && primary.name == primaryName).ToString(), "True"),
                InvokeStep(0, null, fixture, () => new object[] { false },
                    () => (fixtures.ReformTest == null && !Find.IdeoManager.IdeosListForReading.Contains(ideology)).ToString(), "True"),
            }), -1);
        }

        private Prepared FestivalLifecycle()
        {
            if (!ModsConfig.IdeologyActive || IdeologyRitualSession() != null || Faction.OfPlayer.ideos?.PrimaryIdeo == null ||
                fixtures.FestivalTest != null || OrderFixture("mp-dlc-ritual-spot") is not { Spawned: true } spot ||
                OrderFixture(TestRitualCaster) is not Pawn { Spawned: true, Downed: false } first ||
                OrderFixture(TestRitualPartner) is not Pawn { Spawned: true, Downed: false } second ||
                first.GetLord() != null || second.GetLord() != null) return Prepared.Skip("no-festival-spot-and-participants");
            var setup = Command(typeof(HskCommandScenarios), nameof(SetFestivalFixture));
            var compare = Command(typeof(HskCommandScenarios), nameof(CompareFestivalIdentity));
            var show = Command(typeof(Precept_Ritual), nameof(Precept_Ritual.ShowRitualBeginWindow));
            var leave = RegisteredLambda(typeof(LordJob_Ritual), nameof(LordJob_Ritual.GetPawnGizmos), 0);
            var cancel = Command(typeof(LordJob_Ritual), nameof(LordJob_Ritual.Cancel));
            var start = Command(typeof(RitualSession), nameof(RitualSession.Start));
            RitualSession session = null;
            LordJob_Ritual active = null;
            colonyCleanup.Add((() => fixtures.FestivalTest != null, () => ClearFestivalFixture(fixtures, map)));
            Step Fixture(FestivalAction action, Func<bool> check) => InvokeStep(0, null, setup, () => new object[] { action },
                () => check().ToString(), "True");
            return new Prepared(new Queue<Step>(new[]
            {
                Fixture(FestivalAction.Create, () => fixtures.FestivalTest != null),
                InvokeStep(0, null, compare, () => new object[] { true, RegisteredFestivalIdentity(fixtures.FestivalTest) },
                    () => (fixtures.FestivalHostIdentity != null).ToString(), "True"),
                InvokeStep(1, null, compare, () => new object[] { false, RegisteredFestivalIdentity(fixtures.FestivalTest) },
                    () => fixtures.FestivalPeersAgree.ToString(), "True"),
                new Step(players[1], null, show, () => () => fixtures.FestivalTest.ShowRitualBeginWindow(new TargetInfo(spot)),
                    () => ((session = IdeologyRitualSession())?.data.ritual == fixtures.FestivalTest &&
                        session.data.target.Thing == spot).ToString(), "True", TargetMatches: value => ReferenceEquals(value, fixtures.FestivalTest)),
                Fixture(FestivalAction.LimitGuests, () => session.data.assignments.Participants.ToHashSet().SetEquals(new[] { first, second })),
                SessionEdit(0, start, () => session, () => ((active = first.GetLord()?.LordJob as LordJob_Ritual) != null &&
                    active.ritual == fixtures.FestivalTest && second.GetLord() == active.lord).ToString(), "True"),
                new Step(players[1], null, leave, () => () => active.GetPawnGizmos(second).OfType<Command_Action>()
                    .Single(command => !command.Disabled && command.action?.Method == leave).action(),
                    () => (second.GetLord() == null && first.GetLord() == active.lord && active.pawnsForcedToLeave.Contains(second)).ToString(),
                    "True", TargetMatches: value => value?.GetType() == leave.DeclaringType),
                new Step(players[0], null, cancel, () => () => active.Cancel(), () => ((active.lord.CurLordToil is LordToil_End ||
                    !map.lordManager.lords.Contains(active.lord)) &&
                    second.GetLord() != active.lord).ToString(), "True", TargetMatches: value => ReferenceEquals(value, active)),
                Fixture(FestivalAction.Remove, () => fixtures.FestivalTest == null && IdeologyRitualSession() == null),
            }), spot.thingIDNumber);
        }

        private Prepared RoleChangeMenus()
        {
            if (!TryRoleChangeFixture(out var pawn, out var spot, out var ritual, out var roles))
                return Prepared.Skip("no-pawn-with-two-available-ideology-roles");
            roles = roles.Where(role => role.def.defName != "HSKLabNative_Role").ToArray();
            if (roles.Length < 2) return Prepared.Skip("no-pawn-with-two-available-ideology-roles");
            var current = roles[0];
            var other = roles[1];
            var configure = Command(typeof(HskCommandScenarios), nameof(SetFixtureIdeologyRole));
            var socialRemove = RegisteredLambda(typeof(SocialCardUtility), nameof(SocialCardUtility.DrawPawnRoleSelection), 0);
            var socialAssign = RegisteredLambda(typeof(SocialCardUtility), nameof(SocialCardUtility.DrawPawnRoleSelection), 3);
            var dialogRemove = RegisteredLambda(typeof(Dialog_BeginRitual), "DrawRoleSelection", 0);
            var dialogConfirm = RegisteredLambda(typeof(Dialog_BeginRitual), "DrawRoleSelection", 3);
            var removeSession = Command(typeof(RitualSession), nameof(RitualSession.Remove));
            RitualSession session = null;
            bool Opened(Precept_Role role) => (session = IdeologyRitualSession())?.data.ritual == ritual &&
                session.data.target.Thing == spot && session.data.assignments.RoleChangeSelection == role;
            colonyCleanup.Add((() => current.ChosenPawns().Contains(pawn), () => current.Unassign(pawn, generateThoughts: false)));
            colonyCleanup.Add((() => IdeologyRitualSession()?.data.ritual == ritual, () => IdeologyRitualSession().Remove()));
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(0, null, configure, () => new object[] { pawn, current, true }, () => (pawn.Ideo.GetRole(pawn) == current).ToString(), "True"),
                CapturedCallback(1, pawn, socialRemove, () => SocialRoleTarget(socialRemove, pawn, ritual, new TargetInfo(spot), null),
                    () => Opened(null) && pawn.Ideo.GetRole(pawn) == current),
                CapturedCallback(0, pawn, dialogConfirm, () => DialogueRoleTarget(dialogConfirm, session, pawn, current, other, confirmation: true),
                    () => session.data.assignments.RoleChangeSelection == other && pawn.Ideo.GetRole(pawn) == current),
                CapturedCallback(1, pawn, dialogRemove, () => DialogueRoleTarget(dialogRemove, session, pawn, current),
                    () => session.data.assignments.RoleChangeSelection == null && pawn.Ideo.GetRole(pawn) == current),
                SessionEdit(0, removeSession, () => session, () => (IdeologyRitualSession() == null).ToString(), "True"),
                CapturedCallback(1, pawn, socialAssign, () => SocialRoleTarget(socialAssign, pawn, ritual, new TargetInfo(spot), other),
                    () => Opened(other) && pawn.Ideo.GetRole(pawn) == current),
                SessionEdit(0, removeSession, () => session, () => (IdeologyRitualSession() == null).ToString(), "True"),
                InvokeStep(0, null, configure, () => new object[] { pawn, current, false }, () => (pawn.Ideo.GetRole(pawn) == null).ToString(), "True"),
            }), pawn.thingIDNumber);
        }

        private Prepared RoleChangeDirectAssignment()
        {
            if (!TryRoleChangeFixture(out var pawn, out var spot, out var ritual, out var roles) ||
                roles.FirstOrDefault(role => RitualUtility.RoleChangeConfirmation(pawn, null, role).NullOrEmpty()) is not { } selected)
                return Prepared.Skip("no-role-with-direct-assignment");
            var entry = RegisteredLambda(typeof(Dialog_BeginRitual), "DrawRoleSelection", 4);
            var show = Command(typeof(Precept_Ritual), nameof(Precept_Ritual.ShowRitualBeginWindow));
            var configure = Command(typeof(HskCommandScenarios), nameof(SetFixtureIdeologyRole));
            RitualSession session = null;
            colonyCleanup.Add((() => selected.ChosenPawns().Contains(pawn), () => selected.Unassign(pawn, generateThoughts: false)));
            colonyCleanup.Add((() => IdeologyRitualSession()?.data.ritual == ritual, () => IdeologyRitualSession().Remove()));
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(0, ritual, show, () => new object[] { new TargetInfo(spot), null, pawn,
                    new Dictionary<string, Pawn> { ["role_changer"] = pawn } },
                    () => ((session = IdeologyRitualSession())?.data.ritual == ritual && pawn.Ideo.GetRole(pawn) == null).ToString(), "True"),
                CapturedCallback(1, pawn, entry, () => DialogueRoleTarget(entry, session, pawn, null, selected),
                    () => selected.ChosenPawns().Contains(pawn) && pawn.Ideo.GetRole(pawn) == selected),
                SessionEdit(0, Command(typeof(RitualSession), nameof(RitualSession.Remove)), () => session,
                    () => (IdeologyRitualSession() == null).ToString(), "True"),
                InvokeStep(0, null, configure, () => new object[] { pawn, selected, false },
                    () => (pawn.Ideo.GetRole(pawn) == null).ToString(), "True"),
            }), pawn.thingIDNumber);
        }

        private bool TryRoleChangeFixture(out Pawn pawn, out Thing spot, out Precept_Ritual ritual, out Precept_Role[] roles)
        {
            var actor = OrderFixture(TestRitualPartner) as Pawn;
            pawn = actor;
            spot = OrderFixture("mp-dlc-ritual-spot");
            ritual = ModsConfig.IdeologyActive ? pawn?.Ideo?.GetPrecept(PreceptDefOf.RoleChange) as Precept_Ritual : null;
            roles = Array.Empty<Precept_Role>();
            if (IdeologyRitualSession() != null || spot is not { Spawned: true } || ritual == null ||
                pawn is not { Spawned: true, IsFreeNonSlaveColonist: true } || pawn.GetLord() != null || pawn.Ideo.GetRole(pawn) != null)
                return false;
            roles = pawn.Ideo.RolesListForReading.Where(role => role.Active && !role.ChosenPawns().Any() && role.RequirementsMet(actor) &&
                (!role.def.leaderRole || actor.Ideo == Faction.OfPlayer.ideos.PrimaryIdeo)).ToArray();
            return roles.Length > 0;
        }

        private static Type CapturedType(Type type, string field) => AccessTools.Field(type, field).FieldType;

        private static object SocialRoleTarget(MethodInfo entry, Pawn pawn, Precept_Ritual ritual, TargetInfo target, Precept_Role newRole)
        {
            var outer = newRole == null ? entry.DeclaringType : CapturedType(entry.DeclaringType, "CS$<>8__locals2");
            var menu = CallbackTarget(outer, ("roleChangeRitual", ritual), ("ritualTarget", target),
                ("CS$<>8__locals1", CallbackTarget(CapturedType(outer, "CS$<>8__locals1"), ("pawn", pawn))));
            return newRole == null ? menu : CallbackTarget(entry.DeclaringType, ("newRole", newRole), ("CS$<>8__locals2", menu));
        }

        private static object DialogueRoleTarget(MethodInfo entry, RitualSession session, Pawn pawn, Precept_Role current,
            Precept_Role next = null, bool confirmation = false)
        {
            var dialog = new Dialog_BeginRitual(session.data.assignments, session.data.ritual, session.data.target, session.data.outcome);
            var candidateType = confirmation ? CapturedType(entry.DeclaringType, "CS$<>8__locals2") : entry.DeclaringType;
            var outer = next == null ? candidateType : CapturedType(candidateType, "CS$<>8__locals1");
            var menu = CallbackTarget(outer, ("<>4__this", dialog), ("currentRole", current), ("pawn", pawn));
            if (next == null) return menu;
            var choice = CallbackTarget(candidateType, ("newRole", next), ("CS$<>8__locals1", menu));
            return confirmation ? CallbackTarget(entry.DeclaringType,
                ("confirmTextLocal", "ChooseRoleConfirmAssign".Translate(next.Named("ROLE"), pawn.Named("PAWN"))),
                ("extraConfirmText", RitualUtility.RoleChangeConfirmation(pawn, current, next)), ("CS$<>8__locals2", choice)) : choice;
        }
    }
}
