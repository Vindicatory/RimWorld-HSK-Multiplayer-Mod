using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.Client.Factions;
using Multiplayer.Client.Patches;
using Multiplayer.Common;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed class QuicktestNodeTree(DiaNode node) : Dialog_NodeTree(node, false, false, "HSK dialogue fixture");

    [HarmonyPatch(typeof(NodeTreeDialogSync), nameof(NodeTreeDialogSync.SyncDialogOptionByIndex))]
    private static class QuicktestNodeTreeLookup
    {
        private static Dialog_NodeTree FindDialog(WindowStack stack) =>
            HskReplayCompatibility.OpenFixtureOrCurrent(stack.Windows.OfType<Dialog_NodeTree>(),
                HskFullQuicktest.Active ? ActiveFixtures?.ScenarioDialog : null, stack.WindowOfType<Dialog_NodeTree>);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var lookup = AccessTools.Method(typeof(WindowStack), nameof(WindowStack.WindowOfType),
                generics: new[] { typeof(Dialog_NodeTree) });
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(lookup))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.DeclaredMethod(typeof(QuicktestNodeTreeLookup), nameof(FindDialog));
                }
                yield return instruction;
            }
        }
    }

    private static void SetWorldFixture(HskFullGameplay fixtures, Map map, SessionFixtureAction action)
    {
        switch (action)
        {
            case SessionFixtureAction.CreateQuest:
                fixtures.ScenarioQuest = new Quest { id = Find.UniqueIDsManager.GetNextQuestID(), name = "HSK choice fixture" };
                fixtures.ScenarioQuest.AddPart(new QuestPart_Choice
                {
                    choices = new() { new QuestPart_Choice.Choice(), new QuestPart_Choice.Choice() },
                });
                Find.QuestManager.Add(fixtures.ScenarioQuest);
                break;
            case SessionFixtureAction.RemoveQuest:
                if (fixtures.ScenarioQuest != null) Find.QuestManager.Remove(fixtures.ScenarioQuest);
                fixtures.ScenarioQuest = null;
                break;
            case SessionFixtureAction.OpenNodeTree:
            case SessionFixtureAction.OpenPersistentDialog:
                var node = new DiaNode("HSK dialogue fixture");
                var result = new DiaNode("Selected branch");
                result.options.Add(new DiaOption("Close") { resolveTree = true });
                node.options.Add(new DiaOption("Open branch") { link = result });
                var alternate = new DiaNode("Alternate branch");
                alternate.options.Add(new DiaOption("Close") { resolveTree = true });
                node.options.Add(new DiaOption("Open alternate branch") { link = alternate });
                fixtures.ScenarioDialog = action == SessionFixtureAction.OpenNodeTree ? new QuicktestNodeTree(node) :
                    new Dialog_NodeTree(node, false, false, "HSK dialogue fixture");
                if (action == SessionFixtureAction.OpenPersistentDialog)
                {
                    fixtures.ScenarioPersistentDialog = new PersistentDialog_NodeTree(map, fixtures.ScenarioDialog);
                    map.MpComp().mapDialogs.Add(fixtures.ScenarioPersistentDialog);
                }
                else
                {
                    var dialog = fixtures.ScenarioDialog;
                    OnMainThread.Enqueue(() => Find.WindowStack.Add(dialog));
                }
                break;
            case SessionFixtureAction.CloseDialogs:
                if (fixtures.ScenarioPersistentDialog != null)
                    map.MpComp().mapDialogs.Remove(fixtures.ScenarioPersistentDialog);
                if (fixtures.ScenarioDialog is { } closing)
                    OnMainThread.Enqueue(() => Find.WindowStack.TryRemove(closing));
                fixtures.ScenarioDialog = null;
                fixtures.ScenarioPersistentDialog = null;
                break;
            case SessionFixtureAction.CreateWorldObjects:
                fixtures.ScenarioWorldPawn = GenerateWorldFixturePawn();
                fixtures.ScenarioBufferedPawn = GenerateWorldFixturePawn();
                fixtures.ScenarioWorldObject = WorldObjectMaker.MakeWorldObject(
                    DefDatabase<WorldObjectDef>.GetNamed("HSK_QuicktestMenuTarget"));
                fixtures.ScenarioWorldObject.Tile = FindUnoccupiedNeighbor(map);
                break;
            case SessionFixtureAction.RemoveWorldObjects:
                if (fixtures.ScenarioWorldObject != null && Find.WorldObjects.AllWorldObjects.FirstOrDefault(
                    item => item.ID == fixtures.ScenarioWorldObject.ID) is { } worldObject) worldObject.Destroy();
                if (fixtures.ScenarioWorldPawn != null && Find.WorldPawns.AllPawnsAliveOrDead.FirstOrDefault(
                    pawn => pawn.thingIDNumber == fixtures.ScenarioWorldPawn.thingIDNumber) is { } worldPawn)
                    worldPawn.Destroy(DestroyMode.Vanish);
                RetireUnusedPawn(fixtures.ScenarioWorldPawn);
                RetireUnusedPawn(fixtures.ScenarioBufferedPawn);
                fixtures.ScenarioWorldObject = null;
                fixtures.ScenarioWorldPawn = null;
                fixtures.ScenarioBufferedPawn = null;
                if (AccessTools.Field(typeof(FactionCreator), "pawnStore").GetValue(null) is Dictionary<int, List<Pawn>> store)
                    foreach (int id in fixtures.ScenarioPawnBufferIds)
                        if (store.TryGetValue(id, out var buffered))
                        {
                            foreach (var pawn in buffered) RetireUnusedPawn(pawn);
                            store.Remove(id);
                        }
                fixtures.ScenarioPawnBufferIds.Clear();
                break;
        }
    }

    private static void RetireUnusedPawn(Pawn pawn)
    {
        if (pawn is { Destroyed: false, Spawned: false } && !pawn.IsWorldPawn())
            pawn.Destroy(DestroyMode.Vanish);
    }

    private static Pawn GenerateWorldFixturePawn()
    {
        var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist,
            Faction.OfPlayer, forceGenerateNewPawn: true, canGeneratePawnRelations: false, dontGiveWeapon: true));
        if (ModsConfig.IdeologyActive && Faction.OfPlayer.ideos.PrimaryIdeo is { } ideology)
            pawn.ideo.SetIdeo(ideology);
        return pawn;
    }

    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> WorldCases()
        {
            yield return ("mp-quest-choice", run => run.QuestChoice());
            yield return ("mp-quest-accept", run => run.QuestAccept());
            yield return ("mp-node-tree-option", run => run.DialogOption(false));
            yield return ("mp-persistent-dialog-version", run => run.DialogOption(true));
            yield return ("mp-node-tree-option-host", run => run.DialogOption(false, actor: 0));
            yield return ("mp-node-tree-alternate-option", run => run.DialogOption(false, branch: 1));
            yield return ("mp-persistent-dialog-host-version", run => run.DialogOption(true, actor: 0));
            yield return ("mp-persistent-dialog-alternate-option", run => run.DialogOption(true, branch: 1));
            yield return ("mp-persistent-dialog-host-alternate-option", run => run.DialogOption(true, actor: 0, branch: 1));
            yield return ("mp-styling", run => run.Styling());
            yield return ("mp-world-registration", run => run.WorldRegistration());
            yield return ("mp-faction-relation", run => run.FactionRelation());
            foreach (var scenario in ChoiceLetterCases()) yield return scenario;
        }

        private Prepared QuestAccept()
        {
            if (fixtures.ScenarioQuest != null || ColonyPawn is not { Spawned: true } pawn)
                return Prepared.Skip("no-quest-acceptance-fixture");
            Quest quest = null;
            colonyCleanup.Add((() => quest != null && Find.QuestManager.Contains(quest),
                () => SetWorldFixture(fixtures, map, SessionFixtureAction.RemoveQuest)));
            var accept = Command(typeof(Quest), nameof(Quest.Accept));
            return new Prepared(new Queue<Step>(new[]
            {
                SessionFixtureStep(SessionFixtureAction.CreateQuest, () =>
                {
                    quest = fixtures.ScenarioQuest;
                    return (quest?.State == QuestState.NotYetAccepted && Find.QuestManager.Contains(quest)).ToString();
                }, "True"),
                SessionEdit(1, accept, () => quest,
                    () => (quest.State == QuestState.Ongoing && quest.AccepterPawn == pawn && quest.acceptanceTick >= 0).ToString(),
                    "True", pawn),
                SessionFixtureStep(SessionFixtureAction.RemoveQuest,
                    () => (!Find.QuestManager.Contains(quest) && fixtures.ScenarioQuest == null).ToString(), "True"),
            }), pawn.thingIDNumber);
        }

        private Prepared QuestChoice()
        {
            QuestPart_Choice Part() => fixtures.ScenarioQuest.PartsListForReading.OfType<QuestPart_Choice>().Single();
            QuestPart_Choice.Choice selected = null;
            string Created()
            {
                selected = Part().choices[1];
                return Find.QuestManager.Contains(fixtures.ScenarioQuest).ToString();
            }
            return new Prepared(new Queue<Step>(new[]
            {
                SessionFixtureStep(SessionFixtureAction.CreateQuest, Created, "True"),
                InvokeStep(1, null, Command(typeof(PatchQuestChoices), "Choose"),
                    () => new object[] { Part(), 1 },
                    () => (Part().choices.Count == 1 && Part().choices[0] == selected).ToString(), "True"),
                SessionFixtureStep(SessionFixtureAction.RemoveQuest, () => (fixtures.ScenarioQuest == null).ToString(), "True"),
            }), -1);
        }

        private Prepared DialogOption(bool persistent, int actor = 1, int branch = 0)
        {
            var steps = new Queue<Step>();
            DiaNode original = null;
            DiaNode expected = null;
            string Created()
            {
                original = fixtures.ScenarioDialog.curNode;
                expected = original.options[branch].link;
                return (persistent ? fixtures.ScenarioPersistentDialog != null :
                    Find.WindowStack.Windows.Contains(fixtures.ScenarioDialog)).ToString();
            }
            steps.Enqueue(SessionFixtureStep(persistent ? SessionFixtureAction.OpenPersistentDialog : SessionFixtureAction.OpenNodeTree,
                Created, "True") with { Ready = () => persistent || Find.WindowStack.Windows.Contains(fixtures.ScenarioDialog) });
            if (persistent)
            {
                var click = Command(typeof(PersistentDialog), nameof(PersistentDialog.Click));
                Step Click(int peer, int version, int expectedVersion) => SessionEdit(peer, click,
                    () => fixtures.ScenarioPersistentDialog,
                    () => (fixtures.ScenarioDialog.curNode == (expectedVersion == 0 ? original : expected) &&
                        fixtures.ScenarioPersistentDialog.ver == expectedVersion).ToString(), "True", version, branch);
                steps.Enqueue(Click(1 - actor, -1, 0));
                steps.Enqueue(Click(1 - actor, 1, 0));
                steps.Enqueue(Click(actor, 0, 1));
                steps.Enqueue(Click(1 - actor, 0, 1));
            }
            else
                steps.Enqueue(InvokeStep(actor, null, Command(typeof(NodeTreeDialogSync), nameof(NodeTreeDialogSync.SyncDialogOptionByIndex)),
                    () => new object[] { branch }, () => (fixtures.ScenarioDialog.curNode == expected).ToString(), "True"));
            steps.Enqueue(SessionFixtureStep(SessionFixtureAction.CloseDialogs, () => (fixtures.ScenarioDialog == null).ToString(), "True"));
            return new Prepared(steps, -1);
        }

        private Prepared Styling()
        {
            var pawn = fixtures.Formation[0];
            if (!ModsConfig.IdeologyActive || pawn.style == null || pawn.story == null) return Prepared.Skip("no-styling-pawn");
            var before = pawn.story.hairDef;
            var alternate = DefDatabase<HairDef>.AllDefsListForReading.Where(hair => hair != before && hair.styleGender == before.styleGender)
                .OrderBy(hair => hair.defName, StringComparer.Ordinal).FirstOrDefault();
            if (alternate == null) return Prepared.Skip("no-compatible-alternate-hair");
            var entry = Command(typeof(StylingDialog_HandleAccept), nameof(StylingDialog_HandleAccept.StylingDialog_Accept));
            Step Change(int actor, HairDef hair) => InvokeStep(actor, null, entry,
                () => new object[] { new StylingData {
                    pawn = pawn, hair = hair, beard = pawn.style.beardDef, faceTattoo = pawn.style.FaceTattoo,
                    bodyTattoo = pawn.style.BodyTattoo, hairColor = pawn.story.HairColor, apparelColors = new Dictionary<Apparel, Color>(),
                } }, () => pawn.story.hairDef.defName, hair.defName);
            return new Prepared(new Queue<Step>(new[] { Change(1, alternate), Change(0, before) }), pawn.thingIDNumber);
        }

        private Prepared WorldRegistration()
        {
            var player = players[1];
            int tile = FindUnoccupiedNeighbor(map);
            if (tile < 0) return Prepared.Skip("no-unused-world-object-tile");
            var store = (Dictionary<int, List<Pawn>>)AccessTools.Field(typeof(FactionCreator), "pawnStore").GetValue(null);
            if (store.ContainsKey(player)) return Prepared.Skip("existing-faction-pawn-buffer");
            string Sent()
            {
                bool added = store.TryGetValue(player, out var pawns) && pawns.Count == 1 &&
                    pawns[0].thingIDNumber == fixtures.ScenarioBufferedPawn.thingIDNumber;
                if (added) fixtures.ScenarioPawnBufferIds.Add(player);
                return (added && pawns[0].Ideo == fixtures.ScenarioBufferedPawn.Ideo).ToString();
            }
            return new Prepared(new Queue<Step>(new[]
            {
                SessionFixtureStep(SessionFixtureAction.CreateWorldObjects, () => (fixtures.ScenarioWorldObject != null).ToString(), "True"),
                InvokeStep(1, null, Command(typeof(FactionCreator), nameof(FactionCreator.SendPawn)),
                    () => new object[] { player, fixtures.ScenarioBufferedPawn }, Sent, "True"),
                InvokeStep(0, null, Command(typeof(WorldPawnsAdd), "Add"), () => new object[] { fixtures.ScenarioWorldPawn },
                    () => Find.WorldPawns.AllPawnsAliveOrDead.Any(pawn => pawn.thingIDNumber == fixtures.ScenarioWorldPawn.thingIDNumber &&
                        pawn.Ideo == fixtures.ScenarioWorldPawn.Ideo).ToString(), "True"),
                InvokeStep(1, null, Command(typeof(WorldObjectAdd), "Add"), () => new object[] { fixtures.ScenarioWorldObject },
                    () => Find.WorldObjects.AllWorldObjects.Any(item => item.ID == fixtures.ScenarioWorldObject.ID && item.Tile == tile).ToString(), "True"),
                SessionFixtureStep(SessionFixtureAction.RemoveWorldObjects, () => (fixtures.ScenarioWorldObject == null).ToString(), "True"),
            }), -1);
        }

        private Prepared FactionRelation()
        {
            var player = Faction.OfPlayer;
            var other = Find.FactionManager.AllFactions.Where(faction => faction != player && !faction.IsPlayer && !faction.def.permanentEnemy)
                .OrderBy(faction => faction.loadID).FirstOrDefault();
            if (other == null) return Prepared.Skip("no-neutral-relation-fixture");
            var original = player.RelationWith(other);
            var entry = Command(typeof(PawnChangeRelationGizmo), "SetRelation");
            Step Set(int actor, FactionRelationKind kind) => InvokeStep(actor, null, entry, () => new object[] { other, kind },
                () => player.RelationKindWith(other).ToString(), kind.ToString());
            return new Prepared(new Queue<Step>(new[]
            {
                Set(1, original.kind == FactionRelationKind.Hostile ? FactionRelationKind.Neutral : FactionRelationKind.Hostile),
                Set(0, original.kind) with { Details = () => {
                    player.SetRelation(original);
                    return $"restored-faction={other.loadID}/{player.RelationKindWith(other)}";
                } },
            }), -1);
        }

        private Prepared CreateSecondaryFaction()
        {
            if (!Multiplayer.GameComp.multifaction) return Prepared.Skip("requires-multifaction-quicktest");
            int actor = players[1];
            int homeFaction = Multiplayer.session.players.Single(player => player.id == players[0]).factionId;
            var returning = new HskFactionReturn(homeFaction);
            var initialData = Current.Game.InitData;
            string label = $"HSK secondary faction {Find.FactionManager.AllFactions.Count()}";
            var info = new FactionCreationData
            {
                factionName = label,
                startingTile = map.Tile,
                chooseIdeoInfo = new IdeologyData(null, null, null),
                startingPossessions = new List<ThingDefCount>(),
                generateMap = false,
            };
            Faction NewFaction() => Find.FactionManager.AllFactions.SingleOrDefault(faction => faction.Name == label);
            bool Created() => NewFaction() is { } faction && Multiplayer.WorldComp.factionData.ContainsKey(faction.loadID);
            bool BackInColony()
            {
                if (!returning.Ready(Multiplayer.session.myFactionId, Multiplayer.RealPlayerFaction.loadID, NewFaction().loadID,
                    () => Multiplayer.Client.Send(Packets.Client_SetFaction, actor, homeFaction))) return false;
                Current.Game.CurrentMap = map;
                return true;
            }
            return new Prepared(new Queue<Step>(new[]
            {
                SessionFixtureStep(SessionFixtureAction.PrepareFactionCreation, () => (Current.Game.InitData != null).ToString(), "True"),
                InvokeStep(1, null, Command(typeof(FactionCreator), nameof(FactionCreator.CreateFaction)),
                    () => new object[] { actor, info }, () => Created().ToString(), "True")
                    with { Ready = Created, Details = () => { Current.Game.InitData = initialData; return $"created-faction={NewFaction()?.loadID}"; } },
                (SessionFixtureStep(SessionFixtureAction.ConfirmFactionReturn,
                    () => (Multiplayer.session.players.Single(player => player.id == actor).factionId == homeFaction).ToString(), "True"))
                    with { Player = actor, DispatchWhen = BackInColony },
            }), -1);
        }
    }
}
