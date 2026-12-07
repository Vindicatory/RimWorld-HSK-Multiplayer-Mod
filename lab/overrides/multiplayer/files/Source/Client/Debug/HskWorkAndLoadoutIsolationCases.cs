using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Multiplayer.Client.Patches;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> WorkAndLoadoutIsolationCases()
        {
            yield return ("mp-timetable-paste-two-pawns", run => run.PasteTwoTimetables());
            yield return ("work-tab-hourly-type-two-pawns", run => run.EditTwoWorkTabSchedules(workGiver: false));
            yield return ("work-tab-hourly-giver-two-pawns", run => run.EditTwoWorkTabSchedules(workGiver: true));
            yield return ("ce-extended-loadout-two-personal-lists", run => run.EditTwoPersonalLoadouts());
        }

        private Prepared PasteTwoTimetables()
        {
            if (ColonyPawn is not Pawn { Spawned: true, timetable: not null } first ||
                fixtures.Formation.FirstOrDefault() is not Pawn { Spawned: true, timetable: not null } second || first == second)
                return Prepared.Skip("no-two-timetable-pawns");
            var handler = Sync.handlers.OfType<SyncField>().Single(candidate => candidate.targetType == typeof(Pawn) &&
                candidate.memberPath.EndsWith("/timetable/times", StringComparison.Ordinal));
            var member = AccessTools.Field(typeof(Pawn_TimetableTracker), nameof(Pawn_TimetableTracker.times));
            var originalFirst = first.timetable.times.ToList();
            var originalSecond = second.timetable.times.ToList();
            var changedFirst = originalFirst.ToList();
            var changedSecond = originalSecond.ToList();
            changedFirst[6] = changedFirst[6] == TimeAssignmentDefOf.Work ? TimeAssignmentDefOf.Sleep : TimeAssignmentDefOf.Work;
            changedSecond[18] = changedSecond[18] == TimeAssignmentDefOf.Sleep ? TimeAssignmentDefOf.Work : TimeAssignmentDefOf.Sleep;

            colonyCleanup.Add((() => !first.timetable.times.SequenceEqual(originalFirst) || !second.timetable.times.SequenceEqual(originalSecond), () =>
            {
                first.timetable.times = originalFirst.ToList();
                second.timetable.times = originalSecond.ToList();
            }));
            Step Paste(int actor, Pawn pawn, List<TimeAssignmentDef> payload,
                IReadOnlyList<TimeAssignmentDef> expectFirst, IReadOnlyList<TimeAssignmentDef> expectSecond) =>
                new(players[actor], pawn, member, () => () => handler.DoSync(pawn, payload),
                    () => (first.timetable.times.SequenceEqual(expectFirst) && second.timetable.times.SequenceEqual(expectSecond) &&
                        !ReferenceEquals(first.timetable.times, second.timetable.times)).ToString(), "True", FieldHandler: handler);
            return new Prepared(new Queue<Step>(new[]
            {
                Paste(1, first, changedFirst, changedFirst, originalSecond),
                Paste(0, second, changedSecond, changedFirst, changedSecond),
                Paste(0, first, originalFirst, originalFirst, changedSecond),
                Paste(1, second, originalSecond, originalFirst, originalSecond),
            }), first.thingIDNumber);
        }

        private Prepared EditTwoWorkTabSchedules(bool workGiver)
        {
            var extensions = AccessTools.TypeByName("WorkTab.Pawn_Extensions");
            var manager = AccessTools.TypeByName("WorkTab.PriorityManager");
            if (extensions == null || manager == null || OrderFixture("ce-orders-worker") is not Pawn { Spawned: true } first ||
                ColonyPawn is not Pawn { Spawned: true } second || first == second) return Prepared.Skip("no-two-work-tab-pawns");
            var groups = DefDatabase<WorkGiverDef>.AllDefsListForReading.Where(giver => giver.workType != null &&
                !first.WorkTypeIsDisabled(giver.workType) && !second.WorkTypeIsDisabled(giver.workType))
                .GroupBy(giver => giver.workType).ToArray();
            var singleGiverType = groups.Where(group => group.Count() == 1).OrderBy(group => group.Key.defName, StringComparer.Ordinal)
                .Select(group => group.Key).FirstOrDefault();
            Def scope = workGiver ? groups.Where(group => group.Key != singleGiverType).SelectMany(group => group)
                .OrderBy(giver => giver.defName, StringComparer.Ordinal).FirstOrDefault() : singleGiverType;
            if (scope == null) return Prepared.Skip("no-shared-work-type-with-isolated-task");
            var commands = HskWorkTabCommands.Resolve(extensions, manager).ToArray();
            var write = commands[workGiver ? 3 : 1];
            var scopeType = workGiver ? typeof(WorkGiverDef) : typeof(WorkTypeDef);
            var read = AccessTools.DeclaredMethod(extensions, "GetPriority", new[] { typeof(Pawn), scopeType, typeof(int) });
            RequireRegistration(write);
            const int firstHour = 6, secondHour = 19;
            bool originalMode = Find.PlaySettings.useWorkPriorities;
            bool restored = false;
            // Read the hour-by-hour schedules after enabling Work Tab's detailed priority mode.
            int[] firstBefore = null, secondBefore = null;
            int[] ReadSchedule(Pawn pawn) => Enumerable.Range(0, 24).Select(hour =>
                (int)read.Invoke(null, new object[] { pawn, scope, hour })).ToArray();
            bool Snapshot()
            {
                firstBefore = ReadSchedule(first);
                secondBefore = ReadSchedule(second);
                return true;
            }
            static int AlternatePriority(int priority) => priority == 1 ? 2 : 1;
            static bool Matches(int[] current, int[] original, int hour, bool edited) => !current.Where((value, index) =>
                value != (edited && index == hour ? AlternatePriority(original[index]) : original[index])).Any();
            var workSteps = new Queue<Step>();
            if (originalMode) Snapshot();
            else workSteps.Enqueue(InvokeStep(0, null, commands[4], () => new object[] { true },
                () => (Find.PlaySettings.useWorkPriorities && Snapshot()).ToString(), "True"));

            bool Check(bool firstEdited, bool secondEdited) =>
                Matches(ReadSchedule(first), firstBefore, firstHour, firstEdited) &&
                Matches(ReadSchedule(second), secondBefore, secondHour, secondEdited);
            void Restore(Pawn pawn, int[] values)
            {
                var current = ReadSchedule(pawn);
                for (int hour = 0; hour < values.Length; hour++)
                    if (current[hour] != values[hour]) write.Invoke(null, new object[] { pawn, scope, values[hour], hour, true });
            }
            colonyCleanup.Add((() => !restored && ((originalMode != Find.PlaySettings.useWorkPriorities) ||
                firstBefore != null && !Check(false, false)), () =>
            {
                if (firstBefore != null)
                {
                    if (!Find.PlaySettings.useWorkPriorities) commands[4].Invoke(null, new object[] { true });
                    Restore(first, firstBefore);
                    Restore(second, secondBefore);
                }
                if (originalMode != Find.PlaySettings.useWorkPriorities) commands[4].Invoke(null, new object[] { originalMode });
            }));
            Step Edit(int actor, Pawn pawn, int hour, Func<int> value, bool firstEdited, bool secondEdited) =>
                InvokeStep(actor, null, write, () => new object[] { pawn, scope, value(), hour, true },
                    () => Check(firstEdited, secondEdited).ToString(), "True");
            workSteps.Enqueue(Edit(1, first, firstHour, () => AlternatePriority(firstBefore[firstHour]), true, false));
            workSteps.Enqueue(Edit(0, second, secondHour, () => AlternatePriority(secondBefore[secondHour]), true, true));
            workSteps.Enqueue(Edit(0, first, firstHour, () => firstBefore[firstHour], false, true));
            workSteps.Enqueue(Edit(1, second, secondHour, () => secondBefore[secondHour], false, false));
            if (!originalMode)
                workSteps.Enqueue(InvokeStep(0, null, commands[4], () => new object[] { false },
                    () => (restored = !Find.PlaySettings.useWorkPriorities).ToString(), "True"));
            return new Prepared(workSteps, first.thingIDNumber);
        }

        private Prepared EditTwoPersonalLoadouts()
        {
            var manager = AccessTools.TypeByName("CombatExtended.ExtendedLoadout.LoadoutMulti_Manager");
            var genericType = Ce("LoadoutGenericDef");
            if (manager == null || genericType == null || fixtures.Formation.Length < 2 ||
                OrderFixture("ce-order-give-ammo")?.def is not { } ammo || fixtures.Rifle?.def is not { } rifle)
                return Prepared.Skip("no-two-extended-loadout-pawns-and-ammo");
            var owners = (IDictionary)AccessTools.Field(manager, "assignedLoadoutsMulti").GetValue(null);
            var a = fixtures.Formation[0];
            var b = fixtures.Formation[1];
            if (owners[a] is not { } combinedA || owners[b] is not { } combinedB) return Prepared.Skip("no-personal-loadout-owners");
            var left = Property(combinedA, "PersonalLoadout");
            var right = Property(combinedB, "PersonalLoadout");
            if (left == null || right == null || ReferenceEquals(left, right)) return Prepared.Skip("no-distinct-personal-loadouts");
            IList Slots(object owner, string name) => (IList)Property(owner, name);
            if (Slots(left, "OwnSlots").Count != 0 || Slots(right, "OwnSlots").Count != 0 ||
                Slots(combinedA, "Slots").Count != 0 || Slots(combinedB, "Slots").Count != 0)
                return Prepared.Skip("personal-loadout-fixtures-are-not-empty");
            var generic = ((IEnumerable)AccessTools.Property(typeof(DefDatabase<>).MakeGenericType(genericType), "AllDefsListForReading")
                .GetValue(null)).Cast<Def>().OrderBy(def => def.defName, StringComparer.Ordinal).FirstOrDefault();
            if (generic == null) return Prepared.Skip("no-generic-loadout-definition");
            var addSpecific = HskExtendedLoadoutOwners.SlotAdder(false);
            var addGeneric = HskExtendedLoadoutOwners.SlotAdder(true);
            var remove = Command(Ce("Dialog_ManageLoadouts"), "RemoveSlot");
            int genericCount = Math.Max(1, (int)Field(generic, "defaultCount"));
            string ReadSlots(object owner, string name) => string.Join(",", Slots(owner, name).Cast<object>().Select(slot =>
                $"{((Def)Field(slot, "_def")).defName}*{Property(slot, "count")}"));
            bool Check(string aSlots, string bSlots) => ReadSlots(left, "OwnSlots") == aSlots && ReadSlots(combinedA, "Slots") == aSlots &&
                ReadSlots(right, "OwnSlots") == bSlots && ReadSlots(combinedB, "Slots") == bSlots;
            void Clear(object owner)
            {
                for (int index = Slots(owner, "OwnSlots").Count - 1; index >= 0; index--)
                    remove.Invoke(null, new[] { owner, (object)index });
            }
            colonyCleanup.Add((() => !Check("", ""), () => { Clear(left); Clear(right); }));
            Step Edit(int player, System.Reflection.MethodInfo method, string expectedA, string expectedB, params object[] args) =>
                InvokeStep(player, null, method, () => args, () => Check(expectedA, expectedB).ToString(), "True");
            string weaponSlot = $"{rifle.defName}*1";
            string ammoSlot = $"{ammo.defName}*12";
            string genericSlot = $"{generic.defName}*{genericCount}";
            return new Prepared(new Queue<Step>(new[]
            {
                Edit(1, addSpecific, weaponSlot, "", left, rifle, 1),
                Edit(0, addSpecific, weaponSlot, ammoSlot, right, ammo, 12),
                Edit(1, addGeneric, weaponSlot + "," + genericSlot, ammoSlot, left, generic),
                Edit(0, remove, genericSlot, ammoSlot, left, 0),
                Edit(1, remove, genericSlot, "", right, 0),
                Edit(0, remove, "", "", left, 0),
            }), a.thingIDNumber);
        }
    }
}
