using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private readonly List<(Func<bool> Pending, Action Restore)> colonyCleanup = new();
        private readonly Dictionary<int, string> colonyCleanupOwners = new();

        private IEnumerable<string> PendingColonyCleanup() => colonyCleanup.Select((cleanup, index) => (cleanup, index))
            .Where(entry => entry.cleanup.Pending())
            .Select(entry => colonyCleanupOwners.GetValueOrDefault(entry.index, "untracked"))
            .Distinct();

        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> ColonyManagementCases()
        {
            yield return ("mp-pawn-controls", run => run.PawnControls());
            yield return ("mp-pawn-schedule-and-work", run => run.PawnSchedule());
            yield return ("mp-drug-policy-lifecycle", run => run.DrugPolicies());
            yield return ("mp-apparel-policy-lifecycle", run => run.ApparelPolicies());
            yield return ("mp-food-policy-lifecycle", run => run.FoodPolicies());
            yield return ("mp-reading-policy-lifecycle", run => run.ReadingPolicies());
            yield return ("mp-allowed-area-lifecycle", run => run.AllowedAreas());
            yield return ("mp-colony-bed-controls", run => run.BedControls());
            yield return ("mp-production-bill-lifecycle", run => run.ProductionBills());
            yield return ("mp-colony-stockpile-controls", run => run.StockpileControls());
            yield return ("mp-research-project-selection", run => run.ResearchSelection());
            yield return ("mp-colony-designation-lifecycle", run => run.ColonyDesignation());
            yield return ("mp-colony-heater-controls", run => run.HeaterControls());
            yield return ("mp-colony-gathering-spot", run => run.GatheringSpot());
            yield return ("mp-pawn-inventory-stock", run => run.InventoryStock());
        }

        private Pawn ColonyPawn => OrderFixture("mp-colony-pawn") as Pawn;

        private Prepared PawnControls()
        {
            if (ColonyPawn is not { Spawned: true, Downed: false } pawn || pawn.drafter == null || pawn.story == null)
                return Prepared.Skip("no-colony-pawn-controls");
            var queue = new Queue<Step>();
            var drafter = pawn.drafter;
            var drafted = RegisteredSetter(typeof(Pawn_DraftController), nameof(Pawn_DraftController.Drafted));
            bool originalDraft = drafter.Drafted;
            queue.Enqueue(Set(1, drafter, drafted, true, () => drafter.Drafted));
            AddReversibleSetting(queue, drafter, typeof(Pawn_DraftController), nameof(Pawn_DraftController.FireAtWill),
                () => drafter.FireAtWill, !drafter.FireAtWill);
            var originalName = pawn.Name;
            string name = $"Quicktest {pawn.thingIDNumber}";
            var renamed = RegisteredSetter(typeof(Pawn), nameof(Pawn.Name));
            queue.Enqueue(InvokeStep(1, pawn, renamed, () => new object[] { new NameSingle(name) }, () => pawn.Name.ToStringFull, name));
            queue.Enqueue(InvokeStep(0, pawn, renamed, () => new object[] { originalName }, () => pawn.Name.ToStringFull, originalName.ToStringFull));
            AddReversibleSetting(queue, pawn.story, typeof(Pawn_StoryTracker), nameof(Pawn_StoryTracker.Title),
                () => pawn.story.Title, "Quicktest settler");
            queue.Enqueue(Set(0, drafter, drafted, originalDraft, () => drafter.Drafted));
            return new Prepared(queue, pawn.thingIDNumber);
        }

        private Prepared PawnSchedule()
        {
            if (ColonyPawn is not { Spawned: true } pawn || pawn.timetable == null || pawn.workSettings == null ||
                pawn.WorkTypeIsDisabled(WorkTypeDefOf.Hauling))
                return Prepared.Skip("no-colony-schedule-tracker");
            const int hour = 7;
            const int otherHour = 18;
            var timetable = pawn.timetable;
            var original = timetable.times.ToList();
            var copied = original.ToList();
            copied[otherHour] = original[otherHour] == TimeAssignmentDefOf.Sleep ? TimeAssignmentDefOf.Work : TimeAssignmentDefOf.Sleep;
            var assignment = original[hour] == TimeAssignmentDefOf.Work ? TimeAssignmentDefOf.Sleep : TimeAssignmentDefOf.Work;
            var edit = Command(typeof(Pawn_TimetableTracker), nameof(Pawn_TimetableTracker.SetAssignment));
            var field = Sync.handlers.OfType<SyncField>().Single(handler => handler.targetType == typeof(Pawn) &&
                handler.memberPath == $"{typeof(Pawn)}/timetable/times");
            var member = AccessTools.Field(typeof(Pawn_TimetableTracker), "times");
            string Read() => string.Join(",", timetable.times.Select(def => def.defName));
            Step Paste(int actor, List<TimeAssignmentDef> values) => new(players[actor], pawn, member,
                () => () => field.DoSync(pawn, values.ToList()), Read, string.Join(",", values.Select(def => def.defName)),
                FieldHandler: field);

            int EffectivePriority() => pawn.workSettings.GetPriority(WorkTypeDefOf.Hauling);
            int priority = EffectivePriority();
            int changed = priority == 0 ? 3 : 0;
            var work = Command(typeof(Pawn_WorkSettings), nameof(Pawn_WorkSettings.SetPriority));
            Step Work(int actor, int value) => InvokeStep(actor, pawn.workSettings, work,
                () => new object[] { WorkTypeDefOf.Hauling, value },
                () => EffectivePriority().ToString(), value.ToString());

            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, timetable, edit, () => new object[] { hour, assignment },
                    () => timetable.GetAssignment(hour).defName, assignment.defName),
                Paste(0, copied),
                Paste(1, original),
                Work(1, changed),
                Work(0, priority),
            }), pawn.thingIDNumber);
        }

        private Prepared DrugPolicies() => Policies(ColonyPawn?.drugs, typeof(Pawn_DrugPolicyTracker), "CurrentPolicy",
            Current.Game.drugPolicyDatabase, nameof(DrugPolicyDatabase.MakeNewDrugPolicy), () => Current.Game.drugPolicyDatabase.AllPolicies, true);

        private Prepared ApparelPolicies() => Policies(ColonyPawn?.outfits, typeof(Pawn_OutfitTracker), "CurrentApparelPolicy",
            Current.Game.outfitDatabase, nameof(OutfitDatabase.MakeNewOutfit), () => Current.Game.outfitDatabase.AllOutfits);

        private Prepared FoodPolicies() => Policies(ColonyPawn?.foodRestriction, typeof(Pawn_FoodRestrictionTracker), "CurrentFoodPolicy",
            Current.Game.foodRestrictionDatabase, nameof(FoodRestrictionDatabase.MakeNewFoodRestriction), () => Current.Game.foodRestrictionDatabase.AllFoodRestrictions);

        private Prepared ReadingPolicies() => Policies(ColonyPawn?.reading, typeof(Pawn_ReadingTracker), "CurrentPolicy",
            Current.Game.readingPolicyDatabase, nameof(ReadingPolicyDatabase.MakeNewReadingPolicy), () => Current.Game.readingPolicyDatabase.AllReadingPolicies);

        private Prepared InventoryStock()
        {
            if (ColonyPawn?.inventoryStock is not { } inventory)
                return Prepared.Skip("no-pawn-inventory-stock-tracker");
            var group = DefDatabase<InventoryStockGroupDef>.AllDefsListForReading.Where(def => def.min < def.max && def.thingDefs.Count > 1)
                .OrderBy(def => def.defName, StringComparer.Ordinal).FirstOrDefault();
            if (group == null)
                return Prepared.Skip("no-stock-group-with-alternatives");

            int originalCount = inventory.GetDesiredCountForGroup(group);
            var originalThing = inventory.GetDesiredThingForGroup(group);
            var alternate = group.thingDefs.First(def => def != originalThing);
            int changed = originalCount == group.max ? group.min : group.max;
            var count = Command(typeof(Pawn_InventoryStockTracker), nameof(Pawn_InventoryStockTracker.SetCountForGroup));
            var thing = Command(typeof(Pawn_InventoryStockTracker), nameof(Pawn_InventoryStockTracker.SetThingForGroup));
            string Read() => $"{inventory.GetDesiredCountForGroup(group)}/{inventory.GetDesiredThingForGroup(group).defName}";
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, inventory, count, () => new object[] { group, changed }, Read, $"{changed}/{originalThing.defName}"),
                InvokeStep(0, inventory, thing, () => new object[] { group, alternate }, Read, $"{changed}/{alternate.defName}"),
                InvokeStep(1, inventory, thing, () => new object[] { group, originalThing }, Read, $"{changed}/{originalThing.defName}"),
                InvokeStep(0, inventory, count, () => new object[] { group, originalCount }, Read, $"{originalCount}/{originalThing.defName}"),
            }), ColonyPawn.thingIDNumber);
        }

        private Prepared Policies(object tracker, Type trackerType, string property, object database, string create,
            Func<IEnumerable<Policy>> list, bool rename = false)
        {
            if (tracker == null || database == null)
                return Prepared.Skip("no-colony-policy-tracker");
            var initial = list().ToHashSet();
            var selected = AccessTools.Property(trackerType, property);
            if (selected.GetValue(tracker) is not Policy original || !initial.Contains(original))
                return Prepared.Skip("no-current-colony-policy");
            var assign = RegisteredSetter(trackerType, property);
            var delete = Command(database.GetType(), "TryDelete");
            Policy created = null;
            colonyCleanup.Add((() => created != null && list().Contains(created), () =>
            {
                if (ReferenceEquals(selected.GetValue(tracker), created))
                    selected.SetValue(tracker, original);
                delete.Invoke(database, new object[] { created });
            }));
            string Created()
            {
                created = list().SingleOrDefault(policy => !initial.Contains(policy));
                return (created != null && list().Count() == initial.Count + 1).ToString();
            }
            var steps = new Queue<Step>();
            steps.Enqueue(InvokeStep(1, database, Command(database.GetType(), create), () => Array.Empty<object>(), Created, "True"));
            steps.Enqueue(InvokeStep(0, tracker, assign, () => new object[] { created },
                () => ReferenceEquals(selected.GetValue(tracker), created).ToString(), "True"));
            if (rename)
                steps.Enqueue(new Step(players[1], null, RegisteredSetter(typeof(Policy), nameof(Policy.RenamableLabel)),
                    () => () => created.RenamableLabel = "Quicktest alternate drug policy",
                    () => created.RenamableLabel, "Quicktest alternate drug policy",
                    TargetMatches: target => ReferenceEquals(target, created)));
            steps.Enqueue(Set(1, tracker, assign, original, () => (Policy)selected.GetValue(tracker)));
            steps.Enqueue(InvokeStep(0, database, delete, () => new object[] { created },
                () => initial.SetEquals(list()).ToString(), "True"));
            return new Prepared(steps, ColonyPawn.thingIDNumber);
        }

        private static MethodInfo RegisteredSetter(Type type, string name)
        {
            var method = AccessTools.PropertySetter(type, name) ?? throw new MissingMemberException(type.FullName, name);
            RequireRegistration(method);
            return method;
        }

        private Step Set<T>(int actor, object target, MethodInfo setter, T value, Func<T> read) =>
            InvokeStep(actor, target, setter, () => new object[] { value }, () => Equals(value, read()).ToString(), "True");

        private void AddReversibleSetting<T>(Queue<Step> queue, object target, Type type, string name, Func<T> read, T value)
        {
            var setter = RegisteredSetter(type, name);
            var original = read();
            queue.Enqueue(Set(1, target, setter, value, read));
            queue.Enqueue(Set(0, target, setter, original, read));
        }
    }
}
