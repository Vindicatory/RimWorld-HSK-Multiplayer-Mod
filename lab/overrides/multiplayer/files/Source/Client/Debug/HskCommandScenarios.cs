using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Multiplayer.Client.AsyncTime;
using Multiplayer.Common;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Multiplayer.Client;

internal static class HskCommandScenarios
{
    internal static IEnumerable<string> Names => Run.Names;

    private static readonly Type turretType = AccessTools.TypeByName("CombatExtended.Building_TurretGunCE");
    private static readonly Type modesType = turretType?.Assembly.GetType("CombatExtended.CompFireModes");
    private static readonly FieldInfo gun = turretType == null ? null : AccessTools.Field(turretType, "gunInt");
    private static ScheduledCommand replaying;
    private static Run current;

    internal static void Begin(Map map, Action<string, string, string> report) => current = new Run(map, report);
    internal static bool Advance() => current == null || current.Advance();
    internal static void End(string reason)
    {
        var run = current;
        current = null;
        run?.End(reason);
    }

    private sealed record Step(int Player, object Target, MemberInfo Entry, Func<Action> ResolveControl,
        Func<string> Read, string Expected);

    private sealed record Prepared(Queue<Step> Steps, int ThingId, string Reason = null)
    {
        public static Prepared Skip(string reason) => new(null, -1, reason);
    }

    private sealed class Run
    {
        private static readonly (string Name, Func<Run, Prepared> Prepare)[] cases =
        {
            ("ce-fire-mode-command", run => run.PrepareMode("ToggleFireMode", "currentFireModeInt", "availableFireModes")),
            ("ce-aim-mode-command", run => run.PrepareMode("ToggleAimMode", "currentAimModeInt", "availableAimModes")),
            ("ce-target-mode-command", run => run.PrepareMode("ChangeTargetMode", "targetMode", null)),
            ("ce-hold-fire-command", run => run.PrepareHoldFire()),
            ("wreck-designation-command", run => run.PrepareWreck()),
            ("forbid-item-command", run => run.PrepareForbid()),
        };

        public static IEnumerable<string> Names => cases.Select(test => test.Name);
        private readonly Map map;
        private readonly Action<string, string, string> report;
        private readonly int[] players;
        private readonly List<string> evidence = new();
        private int caseIndex;
        private Prepared prepared;
        private Step active;
        private HskScenarioReplay probe;

        public Run(Map map, Action<string, string, string> report)
        {
            this.map = map;
            this.report = report;
            players = Multiplayer.session.players.Where(player => !player.IsArbiter && player.status == PlayerStatus.Playing)
                .Select(player => player.id).Distinct().OrderBy(id => id).ToArray();
        }

        public bool Advance()
        {
            if (caseIndex == cases.Length)
                return true;
            if (players.Length != 2 || map.AsyncTime().DesiredTimeSpeed != TimeSpeed.Paused)
            {
                string reason = players.Length != 2 ? "requires-two-players" : active == null ? "requires-paused-map" : "map-resumed-during-command";
                if (active != null)
                    FinishCase("FAIL", reason);
                End(reason);
                return true;
            }

            try
            {
                return AdvanceCase();
            }
            catch (Exception exception)
            {
                Log.Error($"HSK command scenario {cases[caseIndex].Name}: {exception}");
                FinishCase("FAIL", exception.GetType().Name);
                End("previous-command-failed");
                return true;
            }
        }

        private bool AdvanceCase()
        {
            if (active != null)
            {
                string result = probe.Result(TickPatch.Timer);
                if (result == null)
                    return false;
                string actual = active.Read();
                string entry = active.Entry is Type type ? type.FullName : $"{active.Entry.DeclaringType?.FullName}.{active.Entry.Name}";
                string detail = FormattableString.Invariant($"{entry}@{probe.Tick}/p{active.Player}:{actual}");
                if (result != "replayed" || actual != active.Expected)
                {
                    FinishCase("FAIL", result == "replayed" ? $"unexpected-state:{detail}:expected={active.Expected}" : $"{result}:{detail}");
                    End("previous-command-failed");
                    return true;
                }
                evidence.Add(detail + FormattableString.Invariant(
                    $":rng={map.AsyncTime().randState:X16}:ids={Find.UniqueIDsManager.nextThingID},{Find.UniqueIDsManager.nextJobID}"));
                active = null;
            }

            prepared ??= cases[caseIndex].Prepare(this);
            if (prepared.Reason != null)
            {
                FinishCase("SKIP", prepared.Reason);
                return false;
            }
            if (prepared.Steps.Count == 0)
            {
                FinishCase("PASS", $"thing={prepared.ThingId}|{string.Join("|", evidence)}");
                return false;
            }

            var step = active = prepared.Steps.Dequeue();
            probe = new HskScenarioReplay(TickPatch.Timer, step.Player);
            if (Multiplayer.session.playerId == step.Player)
                OnMainThread.Enqueue(() => Dispatch(step));
            return false;
        }

        private void Dispatch(Step step)
        {
            if (current != this || active != step || Multiplayer.session?.desynced != false)
                return;
            if (!Multiplayer.ShouldSync || Multiplayer.GhostMode || Find.CurrentMap != map || map.AsyncTime().DesiredTimeSpeed != TimeSpeed.Paused)
            {
                Log.Warning($"HSK command scenario could not dispatch {cases[caseIndex].Name} in the actor's map context.");
                return;
            }
            var action = step.Entry is Type && DebugSettings.godMode ? null : step.ResolveControl();
            if (action == null)
            {
                Log.Warning($"HSK command scenario could not find the enabled control for {cases[caseIndex].Name}.");
                return;
            }
            action();
        }

        public void Observe(ScheduledCommand command, MemberInfo entry, object target)
        {
            if (active != null && active.Entry.Equals(entry))
                probe.Observe(command.playerId, command.ticks, ReferenceEquals(active.Target, target));
        }

        public void End(string reason)
        {
            while (caseIndex < cases.Length)
                FinishCase("SKIP", reason);
        }

        private void FinishCase(string status, string details)
        {
            report(cases[caseIndex++].Name, status, details);
            active = null;
            prepared = null;
            evidence.Clear();
        }

        private Prepared PrepareMode(string commandName, string stateName, string choicesName)
        {
            if (gun == null || modesType == null)
                return Prepared.Skip("ce-unavailable");
            var modeField = AccessTools.Field(modesType, stateName);
            var choicesField = choicesName == null ? null : AccessTools.Field(modesType, choicesName);
            var method = AccessTools.DeclaredMethod(modesType, commandName, Type.EmptyTypes);
            if (modeField == null || method == null || (choicesName != null && choicesField == null))
                throw new InvalidOperationException("Combat Extended mode-control binding changed.");

            bool targeting = choicesName == null;
            var aim = targeting ? AccessTools.Field(modesType, "currentAimModeInt") : null;
            foreach (var turret in PlayerTurrets())
            {
                var comp = (gun.GetValue(turret) as ThingWithComps)?.AllComps.Find(modesType.IsInstanceOfType);
                if (comp == null)
                    continue;
                if (targeting && (turret.GetComp<CompMannable>() == null || aim?.GetValue(comp)?.ToString() == "SuppressFire"))
                    continue;
                var choices = targeting ? new[] { "torso", "head", "legs", "automatic" } :
                    (choicesField.GetValue(comp) as IList)?.Cast<object>().Select(value => value.ToString()).ToArray();
                string Read() => modeField.GetValue(comp).ToString();
                int start = choices == null ? -1 : Array.IndexOf(choices, Read());
                if (start < 0 || choices.Length < 2)
                    continue;

                RequireRegistration(method);
                Action Resolve() => turret.GetGizmos().OfType<Command_Action>()
                    .FirstOrDefault(command => !command.Disabled && command.action?.Method.Equals(method) == true)?.action;
                var steps = Enumerable.Range(1, choices.Length).Select(index => new Step(players[(index - 1) % players.Length],
                    comp, method, Resolve, Read, choices[(start + index) % choices.Length]));
                return new Prepared(new Queue<Step>(steps), turret.thingIDNumber);
            }
            return Prepared.Skip("no-player-turret-with-control");
        }

        private Prepared PrepareHoldFire()
        {
            if (turretType == null)
                return Prepared.Skip("ce-unavailable");
            var method = AccessTools.DeclaredMethod(turretType, "ToggleHoldFire", Type.EmptyTypes);
            var hold = AccessTools.Field(turretType, "holdFire");
            var forced = AccessTools.Field(turretType, "forcedTarget");
            var currentTarget = AccessTools.Field(turretType, "currentTargetInt");
            var worldTarget = AccessTools.Field(turretType, "globalTargetInfo");
            var worldMode = AccessTools.Field(turretType, "targetingWorldMap");
            var warmup = AccessTools.Field(turretType, "burstWarmupTicksLeft");
            if (method == null || hold == null || forced == null || currentTarget == null ||
                worldTarget == null || worldMode == null || warmup == null)
                throw new InvalidOperationException("Combat Extended hold-fire binding changed.");
            var turret = PlayerTurrets().FirstOrDefault(thing =>
                forced.GetValue(thing) is LocalTargetInfo { IsValid: false } &&
                currentTarget.GetValue(thing) is LocalTargetInfo { IsValid: false } &&
                worldTarget.GetValue(thing) is GlobalTargetInfo { IsValid: false } &&
                worldMode.GetValue(thing) is false && warmup.GetValue(thing) is 0);
            if (turret == null)
                return Prepared.Skip("no-idle-player-turret");

            RequireRegistration(method);
            Action Resolve() => turret.GetGizmos().OfType<Command_Toggle>()
                .FirstOrDefault(command => !command.Disabled && command.toggleAction?.Method.Equals(method) == true)?.toggleAction;
            return PrepareToggle(turret, turret, method, Resolve, () => (bool)hold.GetValue(turret));
        }

        private IEnumerable<Building> PlayerTurrets() => map.listerThings.AllThings.OfType<Building>()
            .Where(turretType.IsInstanceOfType).Where(turret => turret.Faction == Faction.OfPlayer)
            .OrderBy(turret => turret.thingIDNumber);

        private static void RequireRegistration(MethodInfo method)
        {
            if (!Sync.handlers.OfType<SyncMethod>().Any(handler => handler.method.Equals(method)))
                throw new InvalidOperationException($"Missing registered command {method.Name}.");
        }

        private Prepared PrepareToggle(Thing thing, object target, MethodInfo method, Func<Action> resolve, Func<bool> read)
        {
            bool before = read();
            string Read() => read() ? "on" : "off";
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[0], target, method, resolve, Read, before ? "off" : "on"),
                new Step(players[1], target, method, resolve, Read, before ? "on" : "off"),
            }), thing.thingIDNumber);
        }

        private Prepared PrepareWreck()
        {
            if (players.Any(player => Multiplayer.GameComp.playerData.GetValueOrDefault(player)?.godMode == true))
                return Prepared.Skip("disable-god-mode-on-both-peers");
            var manager = map.designationManager;
            var wreck = map.listerThings.AllThings.OfType<Building>()
                .Where(thing => thing.def.defName is "ShipWreckLanded" or "DropPodLanded")
                .Where(thing => !manager.AllDesignationsOn(thing).Any() && thing.GetStatValue(StatDefOf.WorkToBuild) > 0f)
                .OrderBy(thing => thing.thingIDNumber).FirstOrDefault();
            if (wreck == null)
                return Prepared.Skip("no-unmarked-hsk-wreck");

            string Read() => manager.DesignationOn(wreck, DesignationDefOf.Deconstruct) == null ? "clear" : "marked";
            Action Control(Designator designator) => designator.CanDesignateThing(wreck).Accepted
                ? () => designator.DesignateThing(wreck) : null;
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[0], wreck, typeof(Designator_Deconstruct),
                    () => Control(new Designator_Deconstruct()), Read, "marked"),
                new Step(players[1], wreck, typeof(Designator_Cancel),
                    () => Control(new Designator_Cancel()), Read, "clear"),
            }), wreck.thingIDNumber);
        }

        private Prepared PrepareForbid()
        {
            var thing = map.listerThings.AllThings.OfType<ThingWithComps>()
                .Where(item => item.def.category == ThingCategory.Item && !item.Position.Fogged(map) &&
                    item.GetComp<CompForbiddable>() != null)
                .OrderBy(item => item.thingIDNumber).FirstOrDefault();
            if (thing == null)
                return Prepared.Skip("no-forbiddable-item");

            var comp = thing.GetComp<CompForbiddable>();
            var setter = AccessTools.PropertySetter(typeof(CompForbiddable), nameof(CompForbiddable.Forbidden));
            RequireRegistration(setter);
            Action Resolve() => comp.CompGetGizmosExtra().OfType<Command_Toggle>()
                .FirstOrDefault(command => !command.Disabled && command.hotKey == KeyBindingDefOf.Command_ItemForbid)?.toggleAction;
            return PrepareToggle(thing, comp, setter, Resolve, () => comp.Forbidden);
        }
    }

    internal static void ObserveMethod(SyncMethod handler, object target)
    {
        if (replaying is { type: CommandType.Sync } command)
            current?.Observe(command, handler.method, target);
    }

    internal static void ObserveDesignator(Designator designator, Thing target)
    {
        if (replaying is { type: CommandType.Designator } command)
            current?.Observe(command, designator.GetType(), target);
    }

    [HarmonyPatch]
    private static class CaptureReplay
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(AsyncTimeComp), nameof(AsyncTimeComp.ExecuteCmd));
            yield return AccessTools.Method(typeof(AsyncWorldTimeComp), nameof(AsyncWorldTimeComp.ExecuteCmd));
        }

        static void Prefix(ScheduledCommand cmd, out ScheduledCommand __state)
        {
            __state = replaying;
            replaying = current == null ? null : cmd;
        }

        static void Finalizer(ScheduledCommand __state) => replaying = __state;
    }
}
