using System;
using System.Collections.Generic;
using System.Linq;
using Multiplayer.API;
using Multiplayer.Client.Persistent;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private enum BestowingAction { Open, LimitGuests, Remove }

    internal sealed record BestowingFixture(Quest Quest, BestowingSignalProbe Probe, Pawn Bestower, LordJob_BestowingCeremony Job);

    internal sealed class BestowingSignalProbe : QuestPart
    {
        internal string Signal;
        internal int Count;

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            if (signal.tag == Signal) Count++;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref Signal, "signal");
            Scribe_Values.Look(ref Count, "count");
        }
    }

    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void SetBestowingFixture(BestowingAction action)
    {
        if (!Multiplayer.ExecutingCmds || !HskFullQuicktest.Active || ActiveFixtures is not { } fixtures ||
            Multiplayer.MapContext is not { } map) return;
        if (action == BestowingAction.Remove)
        {
            ClearBestowingFixture(fixtures, map);
            return;
        }
        var target = (Pawn)fixtures.ExtraFixtures["mp-device-advanced-noble"];
        var guest = (Pawn)fixtures.ExtraFixtures["mp-device-advanced-worker"];
        if (action == BestowingAction.LimitGuests)
        {
            var assignments = map.MpComp().sessionManager.GetFirstOfType<RitualSession>().data.assignments;
            foreach (var pawn in assignments.Participants.Where(pawn => pawn != target && pawn != guest && pawn != fixtures.BestowingTest.Bestower).ToArray())
                assignments.RemoveParticipant(pawn);
            if (!assignments.PawnParticipating(guest)) assignments.TryAssignSpectate(guest);
            return;
        }
        if (fixtures.BestowingTest != null) return;

        var bestower = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
            DefDatabase<PawnKindDef>.GetNamed("Empire_Royal_Bestower"), Faction.OfEmpire,
            forceGenerateNewPawn: true, canGeneratePawnRelations: false, allowFood: false));
        var cell = fixtures.RoyalAidCell;
        GenSpawn.Spawn(bestower, cell, map);
        var spot = new LocalTargetInfo(cell + IntVec3.North);
        var job = new LordJob_BestowingCeremony(bestower, target, spot, cell);
        var quest = new Quest
        {
            id = Find.UniqueIDsManager.GetNextQuestID(), name = "Quicktest bestowing", hidden = true,
            root = DefDatabase<QuestScriptDef>.GetNamed("BestowingCeremony"),
        };
        var prefix = $"Quest{quest.id}.Quicktest";
        var probe = new BestowingSignalProbe { Signal = prefix + ".CeremonyFailed" };
        quest.AddPart(probe);
        Find.QuestManager.Add(quest);
        quest.Accept(target);
        var lord = LordMaker.MakeNewLord(Faction.OfEmpire, job, map, new[] { bestower });
        QuestUtility.AddQuestTag(lord, prefix);
        fixtures.BestowingTest = new BestowingFixture(quest, probe, bestower, job);
        lord.GotoToil(lord.Graph.lordToils.OfType<LordToil_BestowingCeremony_Wait>().Single());
    }

    internal static void ClearBestowingFixture(HskFullGameplay fixtures, Map map)
    {
        if (fixtures.BestowingTest is not { } state) return;
        var lord = map.lordManager.lords.FirstOrDefault(candidate => candidate.LordJob is LordJob_BestowingCeremony job &&
            job.bestower?.thingIDNumber == state.Bestower.thingIDNumber);
        var bestower = (lord?.LordJob as LordJob_BestowingCeremony)?.bestower ?? map.mapPawns.AllPawnsSpawned
            .FirstOrDefault(pawn => pawn.thingIDNumber == state.Bestower.thingIDNumber);
        var session = map.MpComp().sessionManager.GetFirstOfType<RitualSession>();
        if (session?.data.organizer?.thingIDNumber == state.Bestower.thingIDNumber) session.Remove();
        if (lord != null) map.lordManager.RemoveLord(lord);
        if (Find.QuestManager.QuestsListForReading.FirstOrDefault(quest => quest.id == state.Quest.id) is { } quest)
            Find.QuestManager.Remove(quest);
        HskFullGameplay.StopFixtureJob(bestower);
        if (bestower is { Destroyed: false }) bestower.Destroy(DestroyMode.Vanish);
        fixtures.BestowingTest = null;
    }

    private sealed partial class Run
    {
        private Prepared BestowingCeremony()
        {
            if (!ModsConfig.RoyaltyActive || !fixtures.RoyalAidCell.IsValid || fixtures.BestowingTest != null || Faction.OfEmpire == null ||
                AdvancedFixture("noble") is not Pawn { Spawned: true, Downed: false } target ||
                AdvancedFixture("worker") is not Pawn { Spawned: true, Downed: false } guest || target.GetLord() != null || guest.GetLord() != null)
                return Prepared.Skip("no-bestowing-site-and-guests");
            var sessions = map.MpComp().sessionManager;
            if (sessions.GetFirstOfType<RitualSession>() != null) return Prepared.Skip("existing-ritual-session");
            BestowingFixture State() => fixtures.BestowingTest;
            LordToil_BestowingCeremony_Wait Waiting() => State().Job.lord.CurLordToil as LordToil_BestowingCeremony_Wait;
            RitualSession opened = null;
            bool Opened() => (opened = sessions.GetFirstOfType<RitualSession>())?.data.organizer == State().Bestower;
            var control = Command(typeof(HskCommandScenarios), nameof(SetBestowingFixture));
            var gizmo = Command(typeof(Command_BestowerCeremony), nameof(Command_BestowerCeremony.ProcessInput));
            var menu = RegisteredLambda(typeof(LordToil_BestowingCeremony_Wait), nameof(LordToil_BestowingCeremony_Wait.ExtraFloatMenuOptions), 0);
            var leave = RegisteredLambda(typeof(LordJob_BestowingCeremony), nameof(LordJob_BestowingCeremony.GetPawnGizmos), 0);
            var cancel = RegisteredLambda(typeof(LordJob_BestowingCeremony), nameof(LordJob_BestowingCeremony.GetPawnGizmos), 2);
            colonyCleanup.Add((() => State() != null, () => ClearBestowingFixture(fixtures, map)));

            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(0, null, control, () => new object[] { BestowingAction.Open }, () => (Waiting() != null).ToString(), "True"),
                InvokeStep(1, null, control, () => new object[] { BestowingAction.Remove },
                    () => (State() == null && sessions.GetFirstOfType<RitualSession>() == null).ToString(), "True"),
                InvokeStep(0, null, control, () => new object[] { BestowingAction.Open }, () => (Waiting() != null).ToString(), "True"),
                new Step(players[1], null, gizmo, () => () => Waiting().GetPawnGizmos(State().Bestower)
                    .OfType<Command_BestowerCeremony>().Single().ProcessInput(new Event { type = EventType.MouseDown, button = 0 }),
                    () => Opened().ToString(), "True", TargetMatches: value => value is Command_BestowerCeremony command && command.job == State().Job),
                SessionEdit(0, Command(typeof(RitualSession), nameof(RitualSession.Remove)), () => opened,
                    () => (sessions.GetFirstOfType<RitualSession>() == null).ToString(), "True"),
                new Step(players[0], null, menu, () => () => Waiting().ExtraFloatMenuOptions(State().Bestower, target)
                    .Single(option => !option.Disabled && option.action?.Method == menu).action(),
                    () => Opened().ToString(), "True", TargetMatches: value => ReferenceEquals(value, Waiting())),
                InvokeStep(0, null, control, () => new object[] { BestowingAction.LimitGuests },
                    () => opened.data.assignments.PawnParticipating(guest).ToString(), "True"),
                SessionEdit(1, Command(typeof(RitualSession), nameof(RitualSession.Start)), () => opened,
                    () => (State().Job.ceremonyStarted && guest.GetLord() == State().Job.lord && target.GetLord() == State().Job.lord).ToString(), "True"),
                new Step(players[0], null, leave, () => () => State().Job.GetPawnGizmos(guest).OfType<Command_Action>()
                    .Single(command => command.action?.Method == leave).action(),
                    () => (guest.GetLord() == null && target.GetLord() == State().Job.lord).ToString(), "True",
                    TargetMatches: value => value?.GetType() == leave.DeclaringType),
                ConfirmOrder(1, target, cancel, () => State().Job.GetPawnGizmos(target).OfType<Command_Action>().Single().action(),
                    () => State().Probe.Count == 1),
                InvokeStep(0, null, control, () => new object[] { BestowingAction.Remove },
                    () => (State() == null && target.GetLord() == null && guest.GetLord() == null).ToString(), "True"),
            }), target.thingIDNumber);
        }
    }
}
