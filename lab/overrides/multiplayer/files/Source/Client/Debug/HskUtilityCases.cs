using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> UtilityCases()
        {
            yield return ("locks-tab-and-gizmo", run => run.PrepareLockModes());
            yield return ("locks-owner-copy-clear", run => run.PrepareLockOwners());
            yield return ("rename-and-remove-labels", run => run.PrepareRenameNames());
            yield return ("rename-color-and-stack-policy", run => run.PrepareRenamePresentation());
            yield return ("armor-rack-ownership-transfer", run => run.PrepareRackAssignment());
            yield return ("rimfridge-rename", run => run.PrepareFridgeRename());
            yield return ("packable-containers-enabled", run => run.PreparePackingSwitch());
            yield return ("tech-advancing-settings", run => run.PrepareTechSettings());
            yield return ("defensive-advanced-controls", run => run.PrepareAdvancedFormation());
            yield return ("snap-out-calm-order", run => run.PrepareSnapOutOrder());
            yield return ("snap-out-safety-attempt", run => run.PrepareSnapOutSafetyAttempt());
            yield return ("snap-out-recovery-drivers", run => run.PrepareSnapOutDrivers());
            yield return ("setup-camp-create-and-enter", run => run.PrepareCampOrder());
        }

        private static object LockData(Thing door) => AccessTools.Method(AccessTools.TypeByName("Locks.LockUtility"), "GetData")
            .Invoke(null, new object[] { door });
        private static object Wanted(Thing door) => Field(LockData(door), "WantedState");
        private static CompRenamableFixture RenameFixture(ThingWithComps thing) =>
            new(thing.AllComps.FirstOrDefault(c => c.GetType().FullName == "RenameEverything.CompRenamable"));

        private Prepared PrepareLockModes()
        {
            if (OrderFixture("locks-door-0") is not Building_Door door) return Prepared.Skip("no-lockable-door");
            var type = AccessTools.TypeByName("Locks.LockGizmo");
            var gizmo = Activator.CreateInstance(type, door);
            var initial = Wanted(door);
            var stateType = initial.GetType();
            bool locked = (bool)Field(initial, "locked");
            var mode = Field(initial, "mode");
            var otherMode = Enum.GetValues(mode.GetType()).Cast<object>().First(v => !Equals(v, mode));
            var steps = new Queue<Step>();
            void Set(Thing target, string name, int actor, Func<object[]> args, Func<string> read, object expected, bool instance)
            {
                var method = Command(instance ? type : AccessTools.TypeByName("Locks.ITab_Lock"), name);
                var step = InvokeStep(actor, instance ? gizmo : null, method, args, read, expected.ToString());
                steps.Enqueue(instance ? step with { TargetMatches = actual => actual?.GetType() == type &&
                    ReferenceEquals(Field(actual, "parent"), target) } : step);
            }

            string Read(string key) => Field(Wanted(door), key).ToString();
            var designation = DefDatabase<DesignationDef>.GetNamed("Locks_Flick");
            string LockRead() => $"{Read("locked")}/{map.designationManager.DesignationOn(door, designation) != null}";
            var state = Wanted(door);
            var currentLock = (bool)Field(Field(LockData(door), "CurrentState"), "locked");
            AccessTools.Field(stateType, "locked").SetValue(state, !currentLock);
            Set(door, "SetWantedStateData", 1, () => new[] { door, state }, LockRead, $"{!currentLock}/True", false);
            Set(door, "InvertLockDesignation", 0, () => Array.Empty<object>(), LockRead, $"{currentLock}/False", true);
            Set(door, "InvertLockFloatMenu", 1, () => new object[] { door, !currentLock }, LockRead, $"{!currentLock}/True", true);
            Set(door, "InvertLockFloatMenu", 0, () => new object[] { door, locked }, LockRead, $"{locked}/{locked != currentLock}", true);
            Set(door, "InvertVisitorFloatMenu", 1, () => new[] { door, otherMode }, () => Read("mode"), otherMode, true);
            Set(door, "InvertVisitorFloatMenu", 0, () => new[] { door, mode }, () => Read("mode"), mode, true);
            foreach (var (name, key) in new[] { ("InvertPetDoorFloatMenu", "petDoor"), ("InvertPensDoorFloatMenu", "pensDoor") })
            {
                bool before = (bool)Field(initial, key);
                Set(door, name, 1, () => new object[] { door, !before }, () => Read(key), !before, true);
                Set(door, name, 0, () => new object[] { door, before }, () => Read(key), before, true);
            }
            return new Prepared(steps, door.thingIDNumber);
        }

        private Prepared PrepareLockOwners()
        {
            if (OrderFixture("locks-door-0") is not Building_Door first ||
                OrderFixture("locks-door-1") is not Building_Door second)
                return Prepared.Skip("no-lock-owner-copy-fixture");
            var owner = fixtures.Formation[0];
            var type = AccessTools.TypeByName("Locks.LockGizmo");
            var gizmo = Activator.CreateInstance(type, first);
            var ownerEdit = Command(AccessTools.TypeByName("Locks.ITab_Lock"), "SetOwnerWantedState");
            var copy = Command(type, "SetOwnersFloatMenu");
            var clear = Command(type, "ClearOwnersFloatMenu");
            string Read() => string.Join("/", new[] { first, second }.Select(d =>
                string.Join(",", ((List<Pawn>)Field(Wanted(d), "owners")).Select(p => p.thingIDNumber))));
            bool Matches(object actual) => actual?.GetType() == type && ReferenceEquals(Field(actual, "parent"), first);
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, null, ownerEdit, () => new object[] { first, owner, false }, Read, $"{owner.thingIDNumber}/"),
                InvokeStep(0, gizmo, copy, () => new object[] { second }, Read, $"{owner.thingIDNumber}/{owner.thingIDNumber}")
                    with { TargetMatches = Matches },
                InvokeStep(1, gizmo, clear, () => new object[] { second }, Read, $"{owner.thingIDNumber}/")
                    with { TargetMatches = Matches },
                InvokeStep(0, null, ownerEdit, () => new object[] { first, owner, true }, Read, "/"),
            }), first.thingIDNumber);
        }

        private Prepared PrepareAdvancedFormation()
        {
            var type = AccessTools.TypeByName("DefensivePositions.DefensivePositionsManager");
            var manager = type == null ? null : AccessTools.Property(type, "Instance").GetValue(null);
            if (manager == null) return Prepared.Skip("no-defensive-positions-manager");
            bool enabled = (bool)Property(manager, "AdvancedModeEnabled");
            int current = (int)Property(manager, "LastAdvancedControlUsed");
            int other = current == 2 ? 1 : 2;
            var toggle = Command(type, "ToggleAdvancedMode");
            var slot = Command(type, "set_LastAdvancedControlUsed");
            string Read() => $"{Property(manager, "AdvancedModeEnabled")}/{Property(manager, "LastAdvancedControlUsed")}";
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, manager, toggle, () => new object[] { !enabled }, Read, $"{!enabled}/{current}"),
                InvokeStep(0, manager, slot, () => new object[] { other }, Read, $"{!enabled}/{other}"),
                InvokeStep(1, manager, slot, () => new object[] { current }, Read, $"{!enabled}/{current}"),
                InvokeStep(0, manager, toggle, () => new object[] { enabled }, Read, $"{enabled}/{current}"),
            }), map.uniqueID);
        }

        private Prepared PreparePackingSwitch()
        {
            var type = AccessTools.TypeByName("PortableContainers.Manager");
            if (type == null) return Prepared.Skip("no-packing-manager");
            var field = AccessTools.DeclaredField(type, "EnablePacking");
            var toggle = Command(AccessTools.TypeByName("PortableContainers.Patches"), "TogglePacking");
            bool initial = (bool)field.GetValue(null);
            return new Prepared(new Queue<Step>(new[]
            {
                DirectFieldStep(1, null, field, !initial),
                InvokeStep(0, null, toggle, () => Array.Empty<object>(), () => field.GetValue(null).ToString(), initial.ToString()),
            }), map.uniqueID);
        }

        private Prepared PrepareTechSettings()
        {
            var type = AccessTools.TypeByName("TechAdvancing.TechAdvancing_Config_Tab");
            if (type == null) return Prepared.Skip("no-tech-advancing");
            var fields = (List<PropertyInfo>)AccessTools.DeclaredMethod(type, "GetSaveableProperties").Invoke(null, null);
            int index = fields.FindIndex(f => f.Name == "ConfigCheckboxIgnoreNonMainTreeTechs");
            if (index < 0) return Prepared.Skip("no-tech-settings-fixture");
            int[] Values() => fields.Select(f => (int)f.GetValue(null)).ToArray();
            var before = Values();
            var changed = (int[])before.Clone();
            changed[index] = before[index] == 0 ? 1 : 0;
            var command = Command(type, "CloseVariableSync");
            string Read() => string.Join(",", Values());
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, null, command, () => new object[] { changed }, Read, string.Join(",", changed)),
                InvokeStep(0, null, command, () => new object[] { before }, Read, string.Join(",", before)),
            }), map.uniqueID);
        }

        private Prepared PrepareFridgeRename()
        {
            if (OrderFixture("rimfridge-0") is not Building fridge) return Prepared.Skip("no-refrigerator-fixture");
            var comp = fridge.AllComps.First(c => c.GetType().FullName == "RimFridge.CompRefrigerator");
            var setter = Command(comp.GetType(), "set_RenamableLabel");
            string Raw() => (string)Field(comp, "buildingLabel");
            var original = Raw();
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, comp, setter, () => new object[] { "HSK Test Fridge" }, Raw, "HSK Test Fridge"),
                InvokeStep(0, comp, setter, () => new object[] { original }, Raw, original),
            }), fridge.thingIDNumber);
        }

        private Prepared PrepareRackAssignment()
        {
            if (OrderFixture("armor-rack-0") is not Building first || OrderFixture("armor-rack-1") is not Building second)
                return Prepared.Skip("no-rack-transfer-fixture");
            var type = AccessTools.TypeByName("ArmorRacks.ThingComps.CompAssignableToPawn_ArmorRacks");
            var racks = new[] { first, second }.Select(b => (CompAssignableToPawn)b.AllComps.First(type.IsInstanceOfType)).ToArray();
            var pawn = fixtures.Formation[1];
            var method = Command(type, "TryAssignPawn");
            string Read() => $"{racks[0].AssignedPawnsForReading.Contains(pawn)}/{racks[1].AssignedPawnsForReading.Contains(pawn)}";
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, racks[0], method, () => new object[] { pawn }, Read, "True/False"),
                InvokeStep(0, racks[1], method, () => new object[] { pawn }, Read, "False/True"),
            }), pawn.thingIDNumber);
        }

        private readonly record struct CompRenamableFixture(ThingComp Comp)
        {
            internal string Name => (string)Property(Comp, "Name");
            internal Color Colour => (Color)Field(Comp, "labelColour");
        }

        private static IList RenameList(params CompRenamableFixture[] items)
        {
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(items[0].Comp.GetType()));
            foreach (var item in items) list.Add(item.Comp);
            return list;
        }

        private Prepared PrepareRenameNames()
        {
            var first = RenameFixture(fixtures.Rifle);
            var second = RenameFixture(fixtures.Knife);
            if (first.Comp == null || second.Comp == null) return Prepared.Skip("no-renamable-fixtures");
            var type = AccessTools.TypeByName("RenameEverything.Dialog_RenameThings");
            var remove = AccessTools.TypeByName("RenameEverything.Command_RemoveNameFloatMenu");
            var utility = AccessTools.TypeByName("RenameEverything.RenameUtility");
            var list = RenameList(first, second);
            var dialog = Activator.CreateInstance(type, list);
            var menu = Activator.CreateInstance(remove);
            bool Match(object value) => value?.GetType() == type &&
                Field(value, "renamableComps") is IList { Count: 2 } items &&
                ReferenceEquals(items[0], first.Comp) && ReferenceEquals(items[1], second.Comp);
            string Read() => $"{first.Name}/{second.Name}";
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, dialog, Command(type, "SetName"), () => new object[] { "HSK Test Gear" }, Read, "HSK Test Gear/HSK Test Gear")
                    with { TargetMatches = Match },
                new Step(players[0], remove, Command(remove, "RemoveNameAction"),
                    () => () => AccessTools.DeclaredMethod(remove, "RemoveNameAction").Invoke(menu, new object[] { first.Comp }),
                    Read, "/HSK Test Gear"),
                InvokeStep(1, null, Command(utility, "RemoveNameGizmoAction"), () => new object[] { second.Comp }, Read, "/"),
            }), first.Comp.parent.thingIDNumber);
        }

        private Prepared PrepareRenamePresentation()
        {
            var first = RenameFixture(fixtures.Rifle);
            var second = RenameFixture(fixtures.Knife);
            if (first.Comp == null || second.Comp == null) return Prepared.Skip("no-renamable-fixtures");
            var multi = AccessTools.TypeByName("RenameEverything.Command_RecolourLabel");
            var single = AccessTools.TypeByName("RenameEverything.Command_RecolourLabelFloatMenu");
            var utility = AccessTools.TypeByName("RenameEverything.RenameUtility");
            string Colours() => ColorUtility.ToHtmlStringRGBA(first.Colour) + "/" + ColorUtility.ToHtmlStringRGBA(second.Colour);
            bool original = (bool)Field(first.Comp, "allowMerge");
            string Merge() => $"{Field(first.Comp, "allowMerge")}/{Field(second.Comp, "allowMerge")}";
            bool untouched = (bool)Field(second.Comp, "allowMerge");
            Step Recolour(int actor, Type type, Color colour, object targets, string expected)
            {
                var method = Command(type, "Callback");
                return new Step(players[actor], type, method,
                    () => () => method.Invoke(Activator.CreateInstance(type), new[] { (object)colour, targets }), Colours, expected);
            }
            return new Prepared(new Queue<Step>(new[]
            {
                Recolour(1, multi, Color.red, RenameList(first, second), "FF0000FF/FF0000FF"),
                Recolour(0, single, Color.blue, first.Comp, "0000FFFF/FF0000FF"),
                Recolour(1, multi, Color.white, RenameList(first, second), "FFFFFFFF/FFFFFFFF"),
                InvokeStep(0, null, Command(utility, "AllowMergeGizmoToggleAction"), () => new object[] { first.Comp }, Merge, $"{!original}/{untouched}"),
                InvokeStep(1, null, Command(utility, "AllowMergeGizmoToggleAction"), () => new object[] { first.Comp }, Merge, $"{original}/{untouched}"),
            }), first.Comp.parent.thingIDNumber);
        }

    }
}
