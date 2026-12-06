using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private const string FacilityPrefix = "mp-facility-";

    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> FacilityActionCases()
        {
            yield return ("mp-facility-door-hold-open", run => run.DoorHoldOpen());
            yield return ("mp-facility-trap-rearm", run => run.TrapRearm());
            yield return ("mp-facility-firefoam-rebuild", run => run.FirefoamRebuild());
            yield return ("mp-facility-power-flick-designation", run => run.PowerFlick());
            yield return ("mp-facility-auto-refuel", run => run.AutoRefuel());
            yield return ("mp-facility-growing-zone-sow", run => run.GrowingZoneToggle("<GetGizmos>b__18_1", zone => zone.allowSow));
            yield return ("mp-facility-growing-zone-cut", run => run.GrowingZoneToggle("<GetGizmos>b__18_3", zone => zone.allowCut));
            yield return ("mp-facility-growing-zone-rename", run => run.RenameGrowingZone());
            yield return ("mp-facility-pen-rename", run => run.RenameAnimalPen());
            yield return ("mp-facility-shelves-link-and-unlink", run => run.LinkShelves());
            yield return ("mp-facility-storage-group-create-and-rename", run => run.CreateAndRenameStorageGroup());
            yield return ("mp-facility-unfinished-product-cancel", run => run.CancelUnfinishedProduct());
            yield return ("mp-facility-harbinger-tree-stockpile", run => run.HarbingerStockpile());
        }

        private Thing Facility(string key) => OrderFixture(FacilityPrefix + key);

        private IEnumerable<Thing> ActiveFacilityActionFixtures() => fixtures.ExtraFixtures
            .Where(pair => pair.Key.StartsWith(FacilityPrefix, StringComparison.Ordinal) && !pair.Value.Destroyed)
            .Select(pair => pair.Value);

        private Zone_Growing FacilityGrowingZone => fixtures.FacilityGrowingZone is { } zone && map.zoneManager.AllZones.Contains(zone)
            ? zone : null;

        private Prepared DoorHoldOpen() => Facility("door") is Building_Door { Spawned: true } door
            ? DeviceToggle(door, door, "<GetGizmos>b__69_1", door.GetGizmos, () => door.HoldOpen)
            : Prepared.Skip("no-player-door");

        private Prepared TrapRearm() => Facility("trap") is Building_Trap { Spawned: true } trap
            ? DeviceToggle(trap, trap, "<GetGizmos>b__23_1", trap.GetGizmos, () => trap.autoRearm)
            : Prepared.Skip("no-player-trap");

        private Prepared FirefoamRebuild() => Facility("popper") is Building_FirefoamPopper { Spawned: true, CanSetAutoRebuild: true } popper
            ? DeviceToggle(popper, popper, "<GetGizmos>b__6_1", popper.GetGizmos, () => popper.autoRebuild)
            : Prepared.Skip("no-firefoam-popper-with-rebuild-control");

        private Prepared PowerFlick()
        {
            var lamp = Facility("lamp");
            if (lamp?.TryGetComp<CompFlickable>() is not { } flick || flick.WantsFlick())
                return Prepared.Skip("no-lamp-with-clear-flick-designation");
            bool powered = flick.SwitchIsOn;
            bool Designated() => map.designationManager.DesignationOn(lamp, DesignationDefOf.Flick) != null;
            string Read() => $"{flick.WantsFlick()}/{Designated()}/{flick.SwitchIsOn}";
            return new Prepared(new Queue<Step>(new[]
            {
                DeviceGizmo(1, lamp, flick, "<CompGetGizmosExtra>b__20_1", flick.CompGetGizmosExtra, Read, $"True/True/{powered}"),
                DeviceGizmo(0, lamp, flick, "<CompGetGizmosExtra>b__20_1", flick.CompGetGizmosExtra, Read, $"False/False/{powered}"),
            }), lamp.thingIDNumber);
        }

        private Prepared AutoRefuel()
        {
            var building = Facility("fuel");
            return building?.TryGetComp<CompRefuelable>() is { } fuel
                ? DeviceToggle(building, fuel, "<CompGetGizmosExtra>b__44_1", fuel.CompGetGizmosExtra, () => fuel.allowAutoRefuel)
                : Prepared.Skip("no-refuelable-building");
        }

        private Prepared GrowingZoneToggle(string method, Func<Zone_Growing, bool> read) => FacilityGrowingZone is { } zone
            ? new Prepared(DeviceToggleSteps(new object[] { zone }, zone, method, zone.GetGizmos, () => read(zone)), -1)
            : Prepared.Skip("no-test-growing-zone");

        private Prepared RenameGrowingZone() => FacilityGrowingZone is { } zone
            ? RenameFacility(zone, typeof(Zone), "Quicktest crops", -1)
            : Prepared.Skip("no-test-growing-zone");

        private Prepared RenameAnimalPen()
        {
            var pen = ActionFixture("pen");
            return pen?.TryGetComp<CompAnimalPenMarker>() is { } marker
                ? RenameFacility(marker, typeof(CompAnimalPenMarker), "Quicktest pen", pen.thingIDNumber)
                : Prepared.Skip("no-test-pen-marker");
        }

        private Prepared RenameFacility(IRenameable target, Type declaring, string label, int id)
        {
            string original = target.RenamableLabel;
            if (label == original) return Prepared.Skip("fixture-name-already-used");
            var method = RegisteredSetter(declaring, nameof(IRenameable.RenamableLabel));
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[1], target, method, () => () => target.RenamableLabel = label, () => target.RenamableLabel, label),
                new Step(players[0], target, method, () => () => target.RenamableLabel = original, () => target.RenamableLabel, original),
            }), id);
        }

        private Prepared LinkShelves()
        {
            if (Facility("shelf-a") is not Building_Storage { storageGroup: null } first ||
                Facility("shelf-b") is not Building_Storage { storageGroup: null } second ||
                Facility("shelf-control") is not Building_Storage { storageGroup: null } control)
                return Prepared.Skip("no-independent-shelf-fixtures");

            var closure = AccessTools.Inner(typeof(StorageGroupUtility), "<>c__DisplayClass5_0");
            var member = AccessTools.Field(closure, "member");
            var link = Command(closure, "<StorageGroupMemberGizmos>b__0");
            var unlink = Command(closure, "<StorageGroupMemberGizmos>b__2");
            bool Linked() => first.storageGroup is { } group && ReferenceEquals(group, second.storageGroup) &&
                group.members.SequenceEqual(new IStorageGroupMember[] { first, second }) && control.storageGroup == null;
            string GroupEvidence() => $"storage-group={first.storageGroup?.loadID.ToString() ?? "none"}";
            bool Matches(object target, Building_Storage shelf) => target?.GetType() == closure && ReferenceEquals(member.GetValue(target), shelf);
            var steps = new[]
            {
                GizmoStep(1, new object[] { first, second }, null, link, () => StorageGroupUtility.StorageGroupMemberGizmos(first),
                    () => Linked().ToString(), "True") with { TargetMatches = target => Matches(target, first), Details = GroupEvidence },
                GizmoStep(0, new object[] { second }, null, unlink, () => StorageGroupUtility.StorageGroupMemberGizmos(second),
                    () => (first.storageGroup == null && second.storageGroup == null && control.storageGroup == null &&
                        !map.storageGroups.groups.Any(group => group.members.Contains(first) || group.members.Contains(second))).ToString(), "True")
                    with { TargetMatches = target => Matches(target, second) },
            };
            return new Prepared(new Queue<Step>(steps), first.thingIDNumber);
        }

        private Prepared CreateAndRenameStorageGroup()
        {
            if (Facility("shelf-control") is not Building_Storage { storageGroup: null } shelf)
                return Prepared.Skip("no-ungrouped-shelf");
            string createdLabel = $"Quicktest storage {shelf.thingIDNumber}";
            string changedLabel = $"{createdLabel} renamed";
            var create = Command(typeof(Dialog_RenameBuildingStorage_CreateNew), "OnRenamed");
            var rename = RegisteredSetter(typeof(StorageGroup), nameof(StorageGroup.RenamableLabel));
            bool GroupHasLabel(string label) => shelf.storageGroup is { } group && group.RenamableLabel == label &&
                group.members.SequenceEqual(new IStorageGroupMember[] { shelf }) && map.storageGroups.groups.Contains(group);
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[1], null, create, () => () => create.Invoke(new Dialog_RenameBuildingStorage_CreateNew(shelf), new object[] { createdLabel }),
                    () => GroupHasLabel(createdLabel).ToString(), "True",
                    TargetMatches: target => target is Dialog_RenameBuildingStorage_CreateNew dialog && ReferenceEquals(dialog.building, shelf)),
                new Step(players[0], null, rename, () => () => shelf.storageGroup.RenamableLabel = changedLabel,
                    () => GroupHasLabel(changedLabel).ToString(), "True",
                    Details: () => $"storage-group={shelf.storageGroup.loadID}", TargetMatches: target => ReferenceEquals(target, shelf.storageGroup)),
            }), shelf.thingIDNumber);
        }

        private Prepared CancelUnfinishedProduct()
        {
            if (Facility("unfinished") is not UnfinishedThing { Spawned: true } unfinished ||
                Facility("ingredients") is not { Spawned: false, stackCount: 8 } cloth || !unfinished.ingredients.Contains(cloth))
                return Prepared.Skip("no-unfinished-product-with-ingredients");
            var start = unfinished.Position;
            return SingleDeviceStep(unfinished, DeviceGizmo(1, unfinished, unfinished, "<GetGizmos>b__28_0", unfinished.GetGizmos,
                () => (unfinished.Destroyed && cloth.Spawned && cloth.Map == map && cloth.Position.InHorDistOf(start, 3f) &&
                    cloth.stackCount == 6).ToString(), "True") with { Details = () => $"returned={cloth.thingIDNumber}@{cloth.Position}" });
        }

        private Prepared HarbingerStockpile()
        {
            if (Facility("tree") is not HarbingerTree { Spawned: true } tree) return Prepared.Skip("no-harbinger-tree");
            var radial = GenRadial.RadialCellsAround(tree.Position, tree.ConsumeRadius, true).ToHashSet();
            if (radial.Any(cell => cell.InBounds(map) && map.zoneManager.ZoneAt(cell) != null))
                return Prepared.Skip("harbinger-tree-near-existing-zone");
            var expected = new HashSet<IntVec3>();
            map.floodFiller.FloodFill(tree.Position, cell => radial.Contains(cell) && Designator_ZoneAdd.IsZoneableCell(cell, map),
                cell => { expected.Add(cell); });
            if (expected.Count == 0) return Prepared.Skip("no-zoneable-tree-cells");
            Zone_Stockpile Stockpile() => map.zoneManager.ZoneAt(tree.Position) as Zone_Stockpile;
            colonyCleanup.Add((() => Stockpile() != null, () => Stockpile()?.Delete()));
            return SingleDeviceStep(tree, DeviceGizmo(0, tree, tree, "CreateCorpseStockpile", tree.GetGizmos,
                () => (Stockpile() is { } zone && expected.SetEquals(zone.Cells) &&
                    !zone.settings.filter.Allows(SpecialThingFilterDefOf.AllowCorpsesUnnatural)).ToString(), "True")
                with { Details = () => $"corpse-stockpile={Stockpile()?.ID}:cells={expected.Count}" });
        }
    }
}
