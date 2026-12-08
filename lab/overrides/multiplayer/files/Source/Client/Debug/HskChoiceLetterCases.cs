using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using Multiplayer.Client.Util;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareLetterCells(HskFullGameplay game, Map map, HskFixtureFootprint<IntVec3> footprint, List<Thing> created)
    {
        // Reserve the letter pawns' cells and the prison entrance together so the native arrest check has a route.
        CellRect LetterArea(IntVec3 cell) => new(cell.x, cell.z, 2, 2);
        var prison = DefDatabase<ThingDef>.GetNamedSilentFail("Bed") != null
            ? CandidateCells(map).FirstOrFallback(center => footprint.TryReserve(CellRect.CenteredOn(center, 2).Cells
                .Concat(LetterArea(center + new IntVec3(-4, 0, 0)).Cells)), IntVec3.Invalid)
            : IntVec3.Invalid;
        if (!prison.IsValid)
        {
            var origin = CandidateCells(map).FirstOrFallback(cell => footprint.TryReserve(LetterArea(cell).Cells), IntVec3.Invalid);
            if (origin.IsValid) game.LetterCells = LetterArea(origin).Cells.ToArray();
            return;
        }

        game.LetterCells = LetterArea(prison + new IntVec3(-4, 0, 0)).Cells.ToArray();
        var doorway = prison + new IntVec3(-2, 0, 0);
        foreach (var cell in CellRect.CenteredOn(prison, 2).EdgeCells)
        {
            var wall = SpawnBuilding(map, cell == doorway ? ThingDefOf.Door : ThingDefOf.Wall, cell, Faction.OfPlayer, created);
            game.ExtraIds.Add(wall.thingIDNumber);
        }
        var bed = (Building_Bed)SpawnBuilding(map, DefDatabase<ThingDef>.GetNamed("Bed"), prison, Faction.OfPlayer, created);
        bed.ForOwnerType = BedOwnerType.Prisoner;
        bed.GetDistrict()?.Notify_RoomShapeOrContainedBedsChanged();
        bed.GetRoom()?.Notify_RoomShapeChanged();
        game.ExtraFixtures.Add("mp-pawn-order-prison-bed", bed);
        game.ExtraIds.Add(bed.thingIDNumber);
    }
}

internal static partial class HskCommandScenarios
{
    private enum LetterFixtureKind { Choose, Joiner, Visitors, Ransom, Child, EnslavedChild, Growth, Creep, Remove }

    internal sealed class ChoiceLetterFixture
    {
        internal Quest Quest;
        internal LetterSignalRecorder Recorder;
        internal Letter Letter;
        internal readonly List<int> PawnIds = new();
    }

    internal sealed class LetterSignalRecorder : QuestPart
    {
        internal string Prefix;
        internal string Last;
        internal Pawn Subject;
        internal int Count;

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            if (Prefix == null || !signal.tag.StartsWith(Prefix, StringComparison.Ordinal)) return;
            Last = signal.tag.Substring(Prefix.Length);
            Count++;
            if (!signal.args.TryGetArg("CHOSEN", out Subject)) signal.args.TryGetArg("SUBJECT", out Subject);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref Prefix, "prefix");
            Scribe_Values.Look(ref Last, "last");
            Scribe_Values.Look(ref Count, "count");
            Scribe_References.Look(ref Subject, "subject");
        }
    }

    private static Faction LetterCaptors() => Find.FactionManager.AllFactionsVisible.FirstOrDefault(faction =>
        !faction.defeated && faction.HostileTo(Faction.OfPlayer) && faction.def.techLevel < TechLevel.Industrial);

    private static Faction LetterVisitors() => Find.FactionManager.AllFactionsVisible.FirstOrDefault(faction =>
        faction != Faction.OfPlayer && !faction.defeated && !faction.HostileTo(Faction.OfPlayer) && faction.def.humanlikeFaction);

    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void SetChoiceLetterFixture(LetterFixtureKind kind)
    {
        if (!Multiplayer.ExecutingCmds || !HskFullQuicktest.Active || ActiveFixtures is not { } fixtures ||
            Multiplayer.MapContext is not { } map) return;
        if (kind == LetterFixtureKind.Remove)
        {
            ClearChoiceLetterFixture(fixtures, map);
            return;
        }
        ClearChoiceLetterFixture(fixtures, map);
        var state = fixtures.ChoiceLetterTest = new ChoiceLetterFixture();
        Pawn Spawn(Faction faction, bool child = false)
        {
            var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, faction,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false, allowFood: false, dontGiveWeapon: true,
                fixedBiologicalAge: child ? 8f : null, fixedChronologicalAge: child ? 8f : null,
                developmentalStages: child ? DevelopmentalStage.Child : DevelopmentalStage.Adult));
            var cell = fixtures.LetterCells[state.PawnIds.Count];
            state.PawnIds.Add(pawn.thingIDNumber);
            GenSpawn.Spawn(pawn, cell, map);
            return pawn;
        }

        string SignalTag(string name) => state.Recorder.Prefix + name;
        Quest QuestFor(Pawn accepter)
        {
            var quest = state.Quest = new Quest
            {
                id = Find.UniqueIDsManager.GetNextQuestID(), name = "Quicktest choice", hidden = true,
                root = DefDatabase<QuestScriptDef>.AllDefsListForReading[0],
            };
            state.Recorder = new LetterSignalRecorder { Prefix = $"Quest{quest.id}.Quicktest." };
            quest.AddPart(state.Recorder);
            Find.QuestManager.Add(quest);
            quest.Accept(accepter);
            return quest;
        }

        T NewLetter<T>(Pawn target = null, Quest quest = null) where T : Letter
        {
            var def = DefDatabase<LetterDef>.AllDefsListForReading.First(candidate => candidate.letterClass == typeof(T));
            var letter = (T)LetterMaker.MakeLetter(def);
            letter.ID = -Find.UniqueIDsManager.GetNextThingID();
            letter.Label = "Quicktest choice";
            if (letter is ChoiceLetter choice)
            {
                choice.Text = "Quicktest letter fixture";
                choice.lookTargets = target == null ? LookTargets.Invalid : new LookTargets(target);
                choice.quest = quest;
            }
            state.Letter = letter;
            return letter;
        }

        switch (kind)
        {
            case LetterFixtureKind.Choose:
                var first = Spawn(Faction.OfPlayer);
                var second = Spawn(Faction.OfPlayer);
                var choose = NewLetter<ChoiceLetter_ChoosePawn>(first, QuestFor(first));
                choose.chosenPawnSignal = SignalTag("Choose");
                choose.pawns.AddRange(new[] { first, second });
                break;
            case LetterFixtureKind.Joiner:
                var organizer = Spawn(Faction.OfPlayer);
                var joiner = NewLetter<ChoiceLetter_AcceptJoiner>(organizer, QuestFor(organizer));
                joiner.signalAccept = SignalTag("Accept");
                joiner.signalReject = SignalTag("Reject");
                break;
            case LetterFixtureKind.Visitors:
                var visitor = Spawn(LetterVisitors());
                var host = Spawn(Faction.OfPlayer);
                var visitors = NewLetter<ChoiceLetter_AcceptVisitors>(visitor, QuestFor(host));
                visitors.pawns.Add(visitor);
                visitors.acceptedSignal = SignalTag("Accept");
                visitors.rejectedSignal = SignalTag("Reject");
                break;
            case LetterFixtureKind.Ransom:
                var captors = LetterCaptors();
                var hostage = Spawn(Faction.OfAncients);
                captors.kidnapped.Kidnap(hostage, null);
                var ransom = NewLetter<ChoiceLetter_RansomDemand>();
                ransom.map = map;
                ransom.faction = captors;
                ransom.kidnapped = hostage;
                ransom.fee = 0;
                break;
            case LetterFixtureKind.Child:
            case LetterFixtureKind.EnslavedChild:
                var child = Spawn(Faction.OfPlayer, child: true);
                if (kind == LetterFixtureKind.EnslavedChild) child.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Slave);
                NewLetter<ChoiceLetter_BabyToChild>(child).Start();
                break;
            case LetterFixtureKind.Growth:
                var pupil = Spawn(Faction.OfPlayer, child: true);
                pupil.ageTracker.growthPoints = 24f;
                pupil.ageTracker.canGainGrowthPoints = false;
                var growth = NewLetter<ChoiceLetter_GrowthMoment>(pupil);
                growth.ConfigureGrowthLetter(pupil, 3, 3, 1, new List<string>(), pupil.Name);
                growth.TrySetChoices();
                break;
            case LetterFixtureKind.Creep:
                var stranger = Spawn(LetterVisitors());
                var speaker = Spawn(Faction.OfPlayer);
                var creep = NewLetter<ChoiceLetter_AcceptCreepJoiner>(stranger, QuestFor(speaker));
                creep.pawn = stranger;
                creep.speaker = speaker;
                creep.signalAccept = SignalTag("Accept");
                creep.signalCapture = SignalTag("Arrest");
                creep.signalReject = SignalTag("Reject");
                break;
        }
        Find.LetterStack.ReceiveLetter(state.Letter, playSound: false);
    }

    private static bool ActiveLetter(Letter letter) => letter != null && Find.LetterStack.LettersListForReading.Contains(letter);

    internal static void ClearChoiceLetterFixture(HskFullGameplay fixtures, Map map)
    {
        if (fixtures.ChoiceLetterTest is not { } state) return;
        var letter = state.Letter is { } fixtureLetter
            ? HskLetterIdentity.Resolve(Find.LetterStack.LettersListForReading,
                Find.Archive.ArchivablesListForReading.OfType<Letter>(), fixtureLetter.ID, fixtureLetter.GetType(), item => item.ID)
            : null;
        if (letter is ChoiceLetter_RansomDemand ransom && ransom.faction.kidnapped.KidnappedPawnsListForReading.Contains(ransom.kidnapped))
            ransom.faction.kidnapped.RemoveKidnappedPawn(ransom.kidnapped);
        if (ActiveLetter(letter)) Find.LetterStack.RemoveLetter(letter);
        if (letter != null) Find.Archive.ArchivablesListForReading.Remove(letter);
        if (state.Quest != null && Find.QuestManager.QuestsListForReading.FirstOrDefault(quest => quest.id == state.Quest.id) is { } quest)
            Find.QuestManager.Remove(quest);
        foreach (var pawn in map.mapPawns.AllPawnsSpawned.Concat(Find.WorldPawns.AllPawnsAliveOrDead)
            .Where(pawn => state.PawnIds.Contains(pawn.thingIDNumber)).Distinct().ToArray())
            if (!pawn.Destroyed)
            {
                HskFullGameplay.StopFixtureJob(pawn);
                pawn.Destroy(DestroyMode.Vanish);
            }
        fixtures.ChoiceLetterTest = null;
    }

    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> ChoiceLetterCases()
        {
            yield return ("mp-letter-choose-pawn", run => run.ChoosePawnLetter());
            yield return ("mp-letter-joiner-accept", run => run.JoinerLetter(accept: true));
            yield return ("mp-letter-joiner-reject", run => run.JoinerLetter(accept: false));
            yield return ("mp-letter-visitors-accept", run => run.VisitorsLetter(accept: true));
            yield return ("mp-letter-visitors-reject", run => run.VisitorsLetter(accept: false));
            yield return ("mp-letter-ransom-accept", run => run.RansomLetter(accept: true));
            yield return ("mp-letter-ransom-reject", run => run.RansomLetter(accept: false));
            yield return ("mp-letter-child-emancipate", run => run.ChildLetter(enslave: false));
            yield return ("mp-letter-child-enslave", run => run.ChildLetter(enslave: true));
            yield return ("mp-letter-growth-choices", run => run.GrowthLetter());
            yield return ("mp-letter-creep-accept", run => run.CreepLetter(0, "Accept"));
            yield return ("mp-letter-creep-arrest", run => run.CreepLetter(1, "Arrest"));
            yield return ("mp-letter-creep-reject", run => run.CreepLetter(2, "Reject"));
        }

        private ChoiceLetterFixture LetterState => fixtures.ChoiceLetterTest;

        private static MethodInfo LetterOption(Type type, string property, int ordinal)
        {
            var entry = MpMethodUtil.GetLambda(type, property, parentMethodType: MethodType.Getter, lambdaOrdinal: ordinal);
            RequireRegistration(entry);
            return entry;
        }

        private Prepared ChoosePawnLetter()
        {
            var entry = RegisteredLambda(typeof(ChoiceLetter_ChoosePawn), "Option_ChoosePawn", 0);
            ChoiceLetter_ChoosePawn Letter() => (ChoiceLetter_ChoosePawn)LetterState.Letter;
            var choice = new Step(players[1], null, entry,
                () => () => Letter().Choices.Skip(1).First(option => option.action?.Method == entry && !option.disabled).action(),
                () => (LetterState.Recorder.Count == 1 && LetterState.Recorder.Last == "Choose" &&
                    LetterState.Recorder.Subject == Letter().pawns[1] && !ActiveLetter(Letter())).ToString(), "True",
                TargetMatches: target => target?.GetType() == entry.DeclaringType);
            return WithLetter(LetterFixtureKind.Choose, choice);
        }

        private Prepared JoinerLetter(bool accept) => SignalLetter(LetterFixtureKind.Joiner,
            LetterOption(typeof(ChoiceLetter_AcceptJoiner), nameof(ChoiceLetter.Choices), accept ? 0 : 1), accept ? "Accept" : "Reject");

        private Prepared VisitorsLetter(bool accept)
        {
            if (LetterVisitors() == null) return Prepared.Skip("no-friendly-visitor-faction");
            return SignalLetter(LetterFixtureKind.Visitors, LetterOption(typeof(ChoiceLetter_AcceptVisitors),
                accept ? "Option_Accept" : "Option_RejectWithCharityConfirmation", accept ? 0 : 1), accept ? "Accept" : "Reject",
                optionLabel: accept ? null : "RejectLetter".Translate().ToString());
        }

        private Prepared CreepLetter(int ordinal, string signal)
        {
            if (!ModsConfig.AnomalyActive || LetterVisitors() == null) return Prepared.Skip("no-creep-joiner-fixture");
            return SignalLetter(LetterFixtureKind.Creep,
                LetterOption(typeof(ChoiceLetter_AcceptCreepJoiner), nameof(ChoiceLetter.Choices), ordinal), signal, staysOpen: ordinal == 1,
                ready: () => ordinal != 1 || (LetterState.Letter is ChoiceLetter_AcceptCreepJoiner letter &&
                    PawnOrderFixture("prison-bed") is Building_Bed { Spawned: true, ForPrisoners: true } bed &&
                    bed.Position.IsInPrisonCell(map) && CaptureUtility.CanArrest(letter.speaker, letter.pawn, out _)));
        }

        private Prepared SignalLetter(LetterFixtureKind kind, MethodInfo entry, string signal, bool staysOpen = false,
            string optionLabel = null, Func<bool> ready = null) =>
            WithLetter(kind, LetterChoice(entry, () =>
            {
                var subject = LetterState.Letter is ChoiceLetter_AcceptVisitors visitors ? visitors.pawns.SingleOrDefault() : null;
                return (LetterState.Recorder.Count == 1 && LetterState.Recorder.Last == signal &&
                    (kind != LetterFixtureKind.Visitors || subject != null && LetterState.Recorder.Subject == subject) &&
                    ActiveLetter(LetterState.Letter) == staysOpen).ToString();
            }, optionLabel), ready);

        private Prepared RansomLetter(bool accept)
        {
            if (LetterCaptors() == null) return Prepared.Skip("no-tribal-captor");
            var entry = LetterOption(accept ? typeof(ChoiceLetter_RansomDemand) : typeof(ChoiceLetter),
                accept ? nameof(ChoiceLetter.Choices) : "Option_Reject", 0);
            return WithLetter(LetterFixtureKind.Ransom, LetterChoice(entry, () =>
            {
                var ransom = (ChoiceLetter_RansomDemand)LetterState.Letter;
                return (!ActiveLetter(ransom) && ransom.kidnapped.Spawned == accept &&
                    (ransom.kidnapped.Map == map) == accept &&
                    ransom.faction.kidnapped.KidnappedPawnsListForReading.Contains(ransom.kidnapped) != accept).ToString();
            }));
        }

        private Prepared ChildLetter(bool enslave)
        {
            if (!ModsConfig.BiotechActive || !ModsConfig.IdeologyActive) return Prepared.Skip("child-status-unavailable");
            var entry = Command(typeof(ChoiceLetter_BabyToChild), enslave ? "ChoseSlave" : "ChoseColonist");
            return WithLetter(enslave ? LetterFixtureKind.Child : LetterFixtureKind.EnslavedChild,
                LetterChoice(entry, () =>
                {
                    var letter = (ChoiceLetter_BabyToChild)LetterState.Letter;
                    return (!ActiveLetter(letter) && letter.pawn.Spawned && letter.pawn.IsSlave == enslave).ToString();
                }));
        }

        private Prepared GrowthLetter()
        {
            if (!ModsConfig.BiotechActive) return Prepared.Skip("growth-letter-unavailable");
            var entry = Command(typeof(ChoiceLetter_GrowthMoment), nameof(ChoiceLetter_GrowthMoment.MakeChoices));
            ChoiceLetter_GrowthMoment Letter() => (ChoiceLetter_GrowthMoment)LetterState.Letter;
            SkillRecord selected = null;
            Passion prior = Passion.None;
            Pawn pupil = null;
            Trait trait = null;
            var step = new Step(players[1], null, entry,
                () => () => Letter().MakeChoices(new List<SkillDef> { selected.def }, trait),
                () => (Letter().choiceMade && selected.passion > prior && Letter().chosenPassions.SequenceEqual(new[] { selected.def }) &&
                    Letter().chosenTrait?.def == trait.def && Letter().chosenTrait?.Degree == trait.Degree &&
                    pupil.story.traits.HasTrait(trait.def, trait.Degree) &&
                    pupil.ageTracker.growthPoints == 0f && pupil.ageTracker.canGainGrowthPoints).ToString(), "True",
                TargetMatches: target => ReferenceEquals(target, Letter()));
            return WithLetter(LetterFixtureKind.Growth, step, () =>
            {
                pupil = Letter().pawn;
                selected = Letter().passionChoices?.Select(pupil.skills.GetSkill).FirstOrDefault(skill => skill.passion != Passion.Major);
                trait = Letter().traitChoices?.FirstOrDefault(choice => !pupil.story.traits.HasTrait(choice.def));
                if (selected == null || trait == null) return false;
                prior = selected.passion;
                return pupil.ageTracker.growthPoints > 0f;
            });
        }

        private Step LetterChoice(MethodInfo entry, Func<string> read, string optionLabel = null) => new(players[1], null, entry,
            () => ((ChoiceLetter)LetterState.Letter).Choices.SingleOrDefault(option => !option.disabled &&
                (optionLabel == null ? option.action?.Method == entry : option.text == optionLabel))?.action,
            read, "True", TargetMatches: target => ReferenceEquals(target, LetterState.Letter));

        private Prepared WithLetter(LetterFixtureKind kind, Step choice, Func<bool> ready = null)
        {
            if (fixtures.LetterCells.Length < 2) return Prepared.Skip("no-choice-letter-space");
            var fixture = Command(typeof(HskCommandScenarios), nameof(SetChoiceLetterFixture));
            colonyCleanup.Add((() => LetterState != null, () => ClearChoiceLetterFixture(fixtures, map)));
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(0, null, fixture, () => new object[] { kind },
                    () => (ActiveLetter(LetterState?.Letter) && (ready?.Invoke() ?? true)).ToString(), "True"),
                choice,
                InvokeStep(0, null, fixture, () => new object[] { LetterFixtureKind.Remove }, () => (LetterState == null).ToString(), "True"),
            }), -1);
        }
    }
}
