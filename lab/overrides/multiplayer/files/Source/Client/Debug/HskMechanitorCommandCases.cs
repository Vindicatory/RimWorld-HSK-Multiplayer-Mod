using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> MechanitorCommandCases()
        {
            yield return ("mp-mech-assign-control-group", run => run.AssignMechControlGroups());
            yield return ("mp-mech-control-group-work-mode", run => run.MechWorkMode());
            yield return ("mp-mech-accent-color", run => run.MechAccentColor());
            yield return ("mp-mech-disconnect-overseer", run => run.DisconnectMech());
            yield return ("mp-band-node-tune", run => run.TuneBandNode());
        }

        private Prepared AssignMechControlGroups()
        {
            if (SettingFixture("carrier") is not Pawn { Spawned: true } mech ||
                mech.GetOverseer()?.mechanitor is not { } tracker || tracker.GetControlGroup(mech) is not { } original ||
                tracker.controlGroups.FirstOrDefault(group => group != original) is not { } other)
                return Prepared.Skip("no-mech-with-two-control-groups");
            var designator = new Designator_MechControlGroup();
            var designatorEntry = RegisteredLambda(typeof(Designator_MechControlGroup), nameof(Designator_MechControlGroup.ProcessInput), 1);
            var tableEntry = RegisteredLambda(typeof(PawnColumnWorker_ControlGroup), "Button_GenerateMenu", 0);
            colonyCleanup.Add((() => tracker.GetControlGroup(mech) != original, () => original.Assign(mech)));
            string label = "AssignMechToControlGroup".Translate(other.Index) + " (" + other.WorkMode.LabelCap.ToString() + ")";
            return new Prepared(new Queue<Step>(new[]
            {
                FloatingChoice(1, new object[] { mech }, designatorEntry, () => designator.ProcessInput(null), label,
                    () => tracker.GetControlGroup(mech) == other && !original.MechsForReading.Contains(mech)),
                new Step(players[0], null, tableEntry, () => () => new PawnColumnWorker_ControlGroup().Button_GenerateMenu(mech)
                    .ToArray().Single(option => option.payload == original && option.option.action?.Method == tableEntry).option.action(),
                    () => (tracker.GetControlGroup(mech) == original && !other.MechsForReading.Contains(mech)).ToString(), "True",
                    TargetMatches: target => target?.GetType() == tableEntry.DeclaringType),
            }), mech.thingIDNumber);
        }

        private Prepared MechWorkMode()
        {
            if (SettingFixture("carrier") is not Pawn { Spawned: true } mech || mech.GetMechControlGroup() is not { } group ||
                DefDatabase<MechWorkModeDef>.AllDefsListForReading.FirstOrDefault(def => def != group.WorkMode) is not { } other)
                return Prepared.Skip("no-mech-work-mode-alternative");
            var original = group.WorkMode;
            var entry = RegisteredLambda(typeof(MechanitorControlGroupGizmo), nameof(MechanitorControlGroupGizmo.GetWorkModeOptions), 1);
            colonyCleanup.Add((() => group.WorkMode != original, () => group.SetWorkMode(original)));
            Step SetMode(int peer, MechWorkModeDef mode) => new(players[peer], null, entry,
                () => () => MechanitorControlGroupGizmo.GetWorkModeOptions(group)
                    .Single(option => option.action?.Method == entry && option.Label == mode.LabelCap.ToString()).action(),
                () => (group.WorkMode == mode && mech.GetMechControlGroup() == group).ToString(), "True",
                TargetMatches: target => target?.GetType() == entry.DeclaringType);
            return new Prepared(new Queue<Step>(new[] { SetMode(1, other), SetMode(0, original) }), mech.thingIDNumber);
        }

        private Prepared MechAccentColor()
        {
            if (!ModsConfig.BiotechActive || Faction.OfPlayer is not { } faction) return Prepared.Skip("no-player-mech-color");
            var entry = RegisteredLambda(typeof(MainTabWindow_Mechs), nameof(MainTabWindow_Mechs.DoWindowContents), 0);
            var original = faction.MechColor;
            var other = original == Color.cyan ? Color.magenta : Color.cyan;
            var target = entry.IsStatic ? null : Activator.CreateInstance(entry.DeclaringType, nonPublic: true);
            colonyCleanup.Add((() => faction.MechColor != original, () => entry.Invoke(target, new object[] { original })));
            Step SetColor(int peer, Color color) => new(players[peer], null, entry, () => () => entry.Invoke(target, new object[] { color }),
                () => (faction.MechColor == color).ToString(), "True",
                TargetMatches: value => entry.IsStatic ? value == null : value?.GetType() == entry.DeclaringType);
            return new Prepared(new Queue<Step>(new[] { SetColor(1, other), SetColor(0, original) }), -1);
        }

        private Prepared DisconnectMech()
        {
            if (SettingFixture("disconnect-mech") is not Pawn { Spawned: true } mech ||
                mech.GetOverseer()?.mechanitor is not { } tracker || tracker.GetControlGroup(mech) == null)
                return Prepared.Skip("no-connected-test-mech");
            return SingleDeviceStep(mech, InvokeStep(1, null,
                Command(typeof(MechanitorUtility), nameof(MechanitorUtility.ForceDisconnectMechFromOverseer)), () => new object[] { mech },
                () => (mech.GetOverseer() == null && !tracker.OverseenPawns.Contains(mech) && tracker.GetControlGroup(mech) == null).ToString(), "True"));
        }

        private Prepared TuneBandNode()
        {
            if (SettingFixture("band-node") is not { Spawned: true } node ||
                node.TryGetComp<CompBandNode>() is not { tunedTo: null, tuningTo: null } comp ||
                SettingFixture("mechanitor") is not Pawn { Spawned: true } pawn || !MechanitorUtility.IsMechanitor(pawn))
                return Prepared.Skip("no-untuned-band-node-and-mechanitor");
            var entry = RegisteredLambda(typeof(CompBandNode), nameof(CompBandNode.CompGetGizmosExtra), 7);
            var capturedPawn = AccessTools.Field(entry.DeclaringType, "localPawn");
            return SingleDeviceStep(node, new Step(players[1], null, entry,
                () => () => UsingSelection(node, () => DriveWindow<FloatMenu>(() =>
                {
                    comp.CompGetGizmosExtra().OfType<Command_Action>().First().action();
                }, menu => menu.options.Single(option => option.action?.Method == entry &&
                    ReferenceEquals(capturedPawn.GetValue(option.action.Target), pawn)).action())),
                () => (comp.tuningTo == pawn && comp.tunedTo == null && comp.tuningTimeLeft > 0).ToString(), "True",
                TargetMatches: target => target?.GetType() == entry.DeclaringType));
        }
    }
}
