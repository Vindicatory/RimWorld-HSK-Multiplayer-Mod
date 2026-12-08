using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> AnimalActionCases()
        {
            yield return ("mp-animal-master", run => run.AnimalMaster());
            yield return ("mp-animal-training", run => run.AnimalTraining());
            yield return ("mp-animal-table-follow-drafted", run => run.AnimalFollow<PawnColumnWorker_FollowDrafted>(
                pawn => pawn.playerSettings.followDrafted));
            yield return ("mp-animal-table-follow-fieldwork", run => run.AnimalFollow<PawnColumnWorker_FollowFieldwork>(
                pawn => pawn.playerSettings.followFieldwork));
            yield return ("mp-animal-table-slaughter-mark", run => run.AnimalSlaughterMark());
            yield return ("mp-animal-table-sterilize-bill", run => run.AnimalSterilizeBill());
            yield return ("mp-pen-display-species", run => run.PenDisplaySpecies());
        }

        private Pawn TestAnimal => ActionFixture("trained-animal") is Pawn { Spawned: true, Dead: false } pawn ? pawn : null;

        private Prepared AnimalMaster()
        {
            if (TestAnimal is not { playerSettings: not null } animal ||
                !animal.training.HasLearned(TrainableDefOf.Obedience) || ColonyPawn is not { Spawned: true } colonist)
                return Prepared.Skip("no-trained-animal-and-master");
            var settings = animal.playerSettings;
            var original = settings.Master;
            var alternative = original == colonist ? null : colonist;
            var setMaster = RegisteredSetter(typeof(Pawn_PlayerSettings), nameof(Pawn_PlayerSettings.Master));
            return new Prepared(new Queue<Step>(new[]
            {
                Set(1, settings, setMaster, alternative, () => settings.Master),
                Set(0, settings, setMaster, original, () => settings.Master),
            }), animal.thingIDNumber);
        }

        private Prepared AnimalTraining()
        {
            if (TestAnimal?.training is not { } training ||
                DefDatabase<TrainableDef>.GetNamedSilentFail("Haul") is not { } trainable ||
                !training.CanAssignToTrain(trainable).Accepted || training.GetWanted(trainable) ||
                trainable.prerequisites?.Any(prerequisite => !training.GetWanted(prerequisite)) == true)
                return Prepared.Skip("no-optional-animal-training-slot");
            var original = DefDatabase<TrainableDef>.AllDefsListForReading.ToDictionary(def => def, training.GetWanted);
            string Read(bool wanted) => original.All(pair =>
                training.GetWanted(pair.Key) == (pair.Key == trainable ? wanted : pair.Value)).ToString();
            var command = Command(typeof(Pawn_TrainingTracker), nameof(Pawn_TrainingTracker.SetWantedRecursive));
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, training, command, () => new object[] { trainable, true }, () => Read(true), "True"),
                InvokeStep(0, training, command, () => new object[] { trainable, false }, () => Read(false), "True"),
            }), TestAnimal.thingIDNumber);
        }

        private static T AnimalColumn<T>() where T : PawnColumnWorker =>
            DefDatabase<PawnColumnDef>.AllDefsListForReading.Select(def => def.Worker).OfType<T>().FirstOrDefault();

        private Prepared AnimalFollow<T>(Func<Pawn, bool> read) where T : PawnColumnWorker
        {
            if (TestAnimal is not { playerSettings: not null } animal || !animal.training.HasLearned(TrainableDefOf.Obedience) ||
                AnimalColumn<T>() is not { } worker ||
                DefDatabase<MainButtonDef>.GetNamedSilentFail("Animals") is not { TabWindow: MainTabWindow_PawnTable tab } tabDef)
                return Prepared.Skip("no-animal-follow-column");
            var command = Command(typeof(T), "SetValue");
            var original = read(animal);
            Step Change(int actor, bool value) => new(players[actor], worker, command, () => () =>
            {
                var previous = Find.MainTabsRoot.OpenTab;
                if (previous != tabDef)
                    Find.MainTabsRoot.SetCurrentTab(tabDef, false);
                try
                {
                    command.Invoke(worker, new object[] { animal, value, tab.table ?? tab.CreateTable() });
                }
                finally
                {
                    if (previous != tabDef)
                        Find.MainTabsRoot.SetCurrentTab(previous, false);
                }
            }, () => read(animal).ToString(), value.ToString());
            return new Prepared(new Queue<Step>(new[] { Change(1, !original), Change(0, original) }), animal.thingIDNumber);
        }

        private Prepared AnimalSlaughterMark()
        {
            if (TestAnimal is not { } animal || AnimalColumn<PawnColumnWorker_Slaughter>() is not { } worker)
                return Prepared.Skip("no-animal-slaughter-column");
            var manager = map.designationManager;
            Designation Mark() => manager.DesignationOn(animal, DesignationDefOf.Slaughter);
            if (Mark() != null) return Prepared.Skip("animal-already-marked");
            colonyCleanup.Add((() => Mark() != null, () => manager.RemoveDesignation(Mark())));
            var set = Command(typeof(PawnColumnWorker_Designator), "DesignationConfirmed");
            var cancel = Command(typeof(DesignationManager), nameof(DesignationManager.RemoveDesignation));
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, worker, set, () => new object[] { animal },
                    () => (Mark()?.target.Thing == animal).ToString(), "True"),
                InvokeStep(0, manager, cancel, () => new object[] { Mark() }, () => (Mark() == null).ToString(), "True"),
            }), animal.thingIDNumber);
        }

        private Prepared AnimalSterilizeBill()
        {
            if (TestAnimal is not { } animal || AnimalColumn<PawnColumnWorker_Sterilize>() is not { } worker ||
                RecipeDefOf.Sterilize == null || animal.health.hediffSet.HasHediff(HediffDefOf.Sterilized))
                return Prepared.Skip("no-animal-sterilization-column");
            var bills = animal.BillStack;
            IEnumerable<Bill> Pending() => bills.Bills.Where(bill => bill.recipe == RecipeDefOf.Sterilize);
            if (Pending().Any()) return Prepared.Skip("animal-already-has-sterilization-bill");
            colonyCleanup.Add((() => Pending().Any(), () =>
            {
                foreach (var bill in Pending().ToArray()) bills.Delete(bill);
            }));
            var add = Command(typeof(PawnColumnWorker_Sterilize), "AddSterilizeOperation");
            var cancel = Command(typeof(PawnColumnWorker_Sterilize), "CancelSterilizeOperations");
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, worker, add, () => new object[] { animal },
                    () => Pending().Count().ToString(), "1"),
                InvokeStep(0, worker, cancel, () => new object[] { animal },
                    () => Pending().Count().ToString(), "0"),
            }), animal.thingIDNumber);
        }

        private Prepared PenDisplaySpecies()
        {
            var pen = ActionFixture("pen");
            if (pen?.TryGetComp<CompAnimalPenMarker>() is not { } marker)
                return Prepared.Skip("no-pen-marker-fixture");
            var species = DefDatabase<ThingDef>.AllDefsListForReading
                .Where(def => def.race?.Roamer == true && !marker.ForceDisplayedAnimalDefs.Contains(def))
                .OrderBy(def => def.defName, StringComparer.Ordinal).FirstOrDefault();
            if (species == null)
                return Prepared.Skip("no-pen-species-slot");
            var initial = marker.ForceDisplayedAnimalDefs.ToHashSet();
            var show = Command(typeof(CompAnimalPenMarker), nameof(CompAnimalPenMarker.AddForceDisplayedAnimal));
            var hide = Command(typeof(CompAnimalPenMarker), nameof(CompAnimalPenMarker.RemoveForceDisplayedAnimal));
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, marker, show, () => new object[] { species },
                    () => (marker.ForceDisplayedAnimalDefs.Count == initial.Count + 1 &&
                        marker.ForceDisplayedAnimalDefs.Contains(species) && initial.IsSubsetOf(marker.ForceDisplayedAnimalDefs)).ToString(), "True"),
                InvokeStep(0, marker, hide, () => new object[] { species },
                    () => initial.SetEquals(marker.ForceDisplayedAnimalDefs).ToString(), "True"),
            }), pen.thingIDNumber);
        }
    }
}
