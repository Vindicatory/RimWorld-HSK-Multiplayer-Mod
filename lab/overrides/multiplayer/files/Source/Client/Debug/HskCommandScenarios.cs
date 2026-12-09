using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using Multiplayer.Client.AsyncTime;
using Multiplayer.Client.Persistent;
using Multiplayer.Common;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    internal static IEnumerable<string> Names(bool full) => Run.Names(full).Append(HskHaulScenario.LiveName);
    internal static string[] ReusableCases(IEnumerable<string> passed, bool samePhase = false) => Run.ReusableCases(passed, samePhase);

    private static readonly Type turretType = AccessTools.TypeByName("CombatExtended.Building_TurretGunCE");
    private static readonly Type modesType = turretType?.Assembly.GetType("CombatExtended.CompFireModes");
    private static readonly FieldInfo gun = turretType == null ? null : AccessTools.Field(turretType, "gunInt");
    private static ScheduledCommand replaying;
    private static Run current;

    internal static void Begin(Map map, Action<string, string, string> report, HskFullGameplay fixtures) =>
        current = new Run(map, report, fixtures);
    internal static bool Advance() => current == null || current.Advance();
    internal static string ActiveCaseName => current?.ActiveCaseName;
    internal static HskFullGameplay ActiveFixtures => current?.Fixtures;
    internal static int WireCommandId(MethodBase method) =>
        Sync.handlers.OfType<SyncMethod>().Single(handler => handler.method == method).syncId;
    internal static void Suspend()
    {
        current?.WriteCoverage();
        current = null;
    }
    internal static bool AdvanceLive(int elapsed, bool timedOut) => current == null || current.AdvanceLive(elapsed, timedOut);
    internal static void End(string reason, bool desynced)
    {
        var run = current;
        current = null;
        run?.Close(reason, desynced);
    }

    private sealed record Step(int Player, object Target, MemberInfo Entry, Func<Action> ResolveControl,
        Func<string> Read, string Expected, Func<string> Details = null, Func<object, bool> TargetMatches = null,
        Func<bool> Ready = null, SyncField FieldHandler = null, MethodBase ObservedSimulation = null,
        SyncHandler ActionHandler = null, string FixtureAction = null, Func<bool> DispatchWhen = null);

    private sealed record Prepared(Queue<Step> Steps, int ThingId, string Reason = null)
    {
        public static Prepared Skip(string reason) => new(null, -1, reason);
    }

    private sealed partial class Run
    {
        private static readonly (string Name, Func<Run, Prepared> Prepare)[] standardCases =
        {
            ("ce-fire-mode-command", run => run.PrepareMode("ToggleFireMode", "currentFireModeInt", "availableFireModes")),
            ("ce-aim-mode-command", run => run.PrepareMode("ToggleAimMode", "currentAimModeInt", "availableAimModes")),
            ("ce-target-mode-command", run => run.PrepareMode("ChangeTargetMode", "targetMode", null)),
            ("ce-hold-fire-command", run => run.PrepareHoldFire()),
            ("wreck-designation-command", run => run.PrepareWreck()),
            ("forbid-item-command", run => run.PrepareForbid()),
            (HskHaulScenario.CommandName, run => run.PrepareHaul()),
        };

        private static readonly (string Name, Func<Run, Prepared> Prepare)[] fullCases =
        {
            ("defensive-position-formation", run => run.PrepareFormation(false)),
            ("stargate-checkpoint-transfer", run => run.PrepareGate()),
            ("defensive-squad-members", run => run.PrepareFormation(true)),
            ("ce-rifle-fire-modes", run => run.PrepareRifleMode("ToggleFireMode", "currentFireModeInt", "availableFireModes")),
            ("ce-rifle-aim-modes", run => run.PrepareRifleMode("ToggleAimMode", "currentAimModeInt", "availableAimModes")),
            ("ce-ammo-selection", run => run.PrepareAmmoSelection()),
            ("ce-rifle-unload-reload", run => run.PrepareRifleReload()),
            ("ce-bipod-controls", run => run.PrepareBipod()),
            ("ce-underbarrel-separate-magazines", run => run.PrepareUnderBarrel("ce-underbarrel-separate")),
            ("ce-underbarrel-shared-magazine", run => run.PrepareUnderBarrel("ce-underbarrel-shared")),
            ("ce-ciws-target-filter", run => run.PrepareCiwsFilter()),
            ("ce-turret-fire-arc", run => run.PrepareFireArc()),
            ("ce-turret-clear-target", run => run.PrepareCeClearTarget()),
            ("ce-melee-equipment", run => run.PrepareMeleeEquipment()),
            ("ce-melee-targeting", run => run.PrepareMeleeTargeting()),
            ("ce-melee-attack-order", run => run.fixtures.MeleeTarget == null ? Prepared.Skip("no-melee-target-site") :
                run.PrepareOrderedJob(run.fixtures.MeleeTarget, run.fixtures.Formation[1], JobDefOf.AttackMelee)),
            ("ce-weapon-attachments", run => run.PrepareWeaponAttachments()),
            ("ce-loadout-edits", run => run.PrepareLoadout()),
            ("ce-loadout-create-copy", run => run.PrepareLoadoutCopy()),
            ("ce-loadout-from-inventory", run => run.PrepareLoadoutFromGear()),
            ("ce-pickup-and-hold-records", run => run.PrepareCePickups()),
            ("ce-loadout-update-order", run => run.PrepareCeUpdateLoadout()),
            ("ce-inventory-tab-orders", run => run.PrepareCeInventoryOrders()),
            ("ce-reload-apparel-order", run => run.PrepareCeReloadApparel()),
            ("ce-give-ammo-order", run => run.PrepareCeGiveAmmo()),
            ("ce-stabilize-orders", run => run.PrepareCeStabilize()),
            ("ce-worn-armor-reload", run => run.PrepareCeWornReload()),
            ("ce-natural-armor-repair", run => run.PrepareCeArmorRepair()),
            ("ce-apparel-launch-order", run => run.PrepareCeApparelVerb("Verb_LaunchProjectileStaticCE", JobDefOf.UseVerbOnThingStatic)),
            ("ce-apparel-single-use-order", run => run.PrepareCeApparelVerb("Verb_ShootCEOneUseStatic", JobDefOf.UseVerbOnThingStaticReserve)),
            ("ce-mech-ammo-order", run => run.PrepareMechAmmoOrder()),
            ("ce-mech-ammo-configuration", run => run.PrepareMechAmmoConfiguration()),
            ("ce-autoloader-replace-policy", run => run.PrepareAutoloader(false)),
            ("ce-autoloader-request-reload", run => run.PrepareAutoloader(true)),
            ("ce-personal-loadout-owners", run => run.PreparePersonalLoadouts()),
            ("ce-extended-picker", run => run.PrepareExtendedPicker()),
            ("ce-extended-loadout-columns", run => run.PrepareLoadoutColumns()),
            ("work-tab-priority-editing", run => run.PrepareWorkTab()),
            ("architect-sleeping-spot", run => run.PrepareCategoryOrder("SleepingSpot", Rot4.East)),
            ("architect-animal-sleeping-spot", run => run.PrepareCategoryOrder("AnimalSleepingSpot", Rot4.North)),
            ("ce-assign-command", run => run.PrepareOrderedJob(run.fixtures.Turret, run.fixtures.Operator, JobDefOf.ManTurret)),
            ("container-open-command", run => run.PrepareContainerOpen()),
            ("wreck-salvage-designation", run => run.PrepareSalvageDesignation()),
            ("wreck-salvage-command", run => run.PrepareOrderedJob(run.fixtures.Wreck, run.fixtures.Salvager, JobDefOf.Deconstruct)),
            ("hygiene-temperature", run => run.Temperature()),
            ("hygiene-septic-threshold", run => run.SepticThreshold()),
            ("rimatomics-camouflage", run => run.Camo()),
            ("rimatomics-target-order", run => run.TargetOrder()),
            ("rimatomics-railgun-target", run => run.RailgunMission()),
            ("rimatomics-reactor-shutdown", run => run.ModePair(Reactor, "IsShutdown", "SCRAM", "Startup")),
            ("rimatomics-auto-throttle", run => run.ModePair(ReactorPanel, "AutoThrottle", "EngageAutoThrottle", "DisengageAutoThrottle")),
            ("rimatomics-reactor-id", run => run.ReactorId()),
            ("rimatomics-reactor-slot", run => run.RodSlot()),
            ("hygiene-kick-designation", run => run.HygieneDesignation(Kick, "kick", "kickOverDes")),
            ("hygiene-drain-designation", run => run.HygieneDesignation(Water, "draindes", "drainOutDes")),
            ("hygiene-assign-bed", run => run.AssignBed()),
            ("hygiene-fill-latrine", run => run.FixtureChange(Latrine, "fill", t => Field(t, "sewage"), t => Field(t, "sewageLimit"))),
            ("hygiene-compost-ready", run => run.FixtureChange(Composter, "tits", t => Property(t, "Progress"), t => 1f)),
            ("hygiene-block-pipe", run => run.FixtureChange(Blockage, "bog", t => Field(t, "blocked"), t => true)),
            ("hygiene-fill-sewage", run => run.FixtureChange(Sewage, "philcollins", t => Field(t, "sewageBuffer"), t => Field(((ThingComp)t).props, "capacity"))),
            ("hygiene-fill-water", run => run.FixtureChange(Water, "FillTank", t => Field(t, "WaterStorage"), t => Field(((ThingComp)t).props, "WaterStorageCap"))),
            ("hygiene-water-quality", run => run.FixtureChange(Water, "contam", t => Field(t, "WaterQuality"), t => "Contaminated")),
            ("rimatomics-radar-intercept", run => run.ResearchSwitch(Radar, "scramblePods", "ScrambleMode")),
            ("rimatomics-radar-detection", run => run.ResearchSwitch(Radar, "threatDetect", "ThreatDetectionMode")),
            ("rimatomics-console-intercept", run => run.ResearchSwitch(ConsoleType, "scramblePods", "ScrambleMode")),
            ("rimatomics-console-alert", run => run.ResearchSwitch(ConsoleType, "BuggerMe", "BuggerMe")),
        };

        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> FullCases() =>
            standardCases.Concat(fullCases).Concat(BuildingSwitches.Select(spec =>
                ($"{spec.Type}.{spec.Method}", (Func<Run, Prepared>)(run => run.PrepareBuildingSwitch(spec)))))
                .Concat(adjustments.Select(spec => ($"{spec.Type}.{spec.Field}", (Func<Run, Prepared>)(run => run.Adjust(spec)))))
                .Concat(finalCases.Where(test => !test.Name.StartsWith("hygiene-unused-", StringComparison.Ordinal) ||
                    HasUnusedAssignment())).Concat(HospitalityCases()).Concat(UtilityCases())
                .Concat(MultiplayerSessionCases()).Concat(FilterAndPlaySettingsCases()).Concat(ColonyManagementCases())
                .Concat(ColonySettingCases()).Concat(IndexedAndDlcSettingCases()).Concat(MapActionCases()).Concat(CargoActionCases())
                .Concat(DeviceActionCases()).Concat(FacilityActionCases()).Concat(PawnOrderCases()).Concat(PawnTreatmentCases())
                .Concat(ColonyControlCases())
                .Concat(CommandTargetIsolationCases())
                .Concat(WorkAndLoadoutIsolationCases())
                .Append(("mp-jobless-path-cleanup", run => run.JoblessPathCleanup()))
                .Append(("mp-session-cleanup", run => run.SessionCleanup()));

        public static IEnumerable<string> Names(bool full) => full
            ? FullCases().Select(test => test.Name).Concat(HskFullGameplay.LiveNames)
            : standardCases.Select(test => test.Name);

        internal static string[] ReusableCases(IEnumerable<string> passed, bool samePhase) => HskQuicktestResumePlan.ReusableCommands(passed,
            FullCases().Select(test => test.Name), isolationGroups.Keys, samePhase);
        private readonly (string Name, Func<Run, Prepared> Prepare)[] cases;
        private readonly HskFullGameplay fixtures;
        private readonly Map map;
        private readonly Action<string, string, string> report;
        private readonly int[] players;
        private readonly List<string> evidence = new();
        private readonly HashSet<Session> leakedSessions = new();
        private HashSet<Session> sessionsBeforeCase;
        private int caseIndex;
        private Prepared prepared;
        private Step active;
        private HskScenarioReplay probe;
        private readonly HashSet<int> caseCommands = new();
        private readonly Dictionary<int, string> assertedCommands = new();
        private readonly HashSet<string> failedSetups;
        private int replayId = -1;
        private HskHaulScenario haul;
        private bool liveReported;
        private bool liveDependenciesChecked;

        internal string ActiveCaseName => caseIndex < cases.Length ? cases[caseIndex].Name : null;
        internal HskFullGameplay Fixtures => fixtures;
        internal void WriteCoverage()
        {
            if (fixtures != null)
                HskFullQuicktest.RecordCoverage(assertedCommands);
        }

        public Run(Map map, Action<string, string, string> report, HskFullGameplay fixtures)
        {
            this.map = map;
            this.report = report;
            this.fixtures = fixtures;
            failedSetups = fixtures == null ? new() : new(HskFullQuicktest.FailedCases);
            cases = fixtures == null ? standardCases : FullCases().Where(test => HskFullQuicktest.Scheduled(test.Name)).ToArray();
            players = Multiplayer.session.players.Where(player => !player.IsArbiter && player.status == PlayerStatus.Playing)
                .Select(player => player.id).Distinct().OrderBy(id => id).ToArray();
        }

        public bool Advance()
        {
            if (caseIndex == cases.Length)
                return true;
            if (players.Length != 2 || !MapPaused)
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
                if (outcomeBeforeCleanup != null)
                    FinishScope(false, exception.GetType().Name);
                else
                    CompleteCase("FAIL", exception.GetType().Name);
                if (fixtures != null)
                    return false;
                End("previous-command-failed");
                return true;
            }
        }

        private bool AdvanceCase()
        {
            if (active != null)
            {
                if (awaitingDispatch && active.DispatchWhen())
                    QueueDispatch(active);
                string result = probe.Result(TickPatch.Timer);
                if (result == null)
                    return false;
                if (result == "replayed" && active.Ready != null && !active.Ready() && TickPatch.Timer - probe.Tick < 600)
                    return false;
                string actual = result == "replayed" ? active.Read() : "not-replayed";
                string entry = active.Entry is Type type ? type.FullName : $"{active.Entry.DeclaringType?.FullName}.{active.Entry.Name}";
                string detail = FormattableString.Invariant($"{entry}@{probe.Tick}/p{active.Player}:{actual}");
                if (active.FixtureAction != null)
                    detail += $"|fixture={active.FixtureAction}";
                if (outcomeBeforeCleanup != null)
                {
                    FinishScope(result == "replayed" && actual == active.Expected, $"{result}:{detail}");
                    return false;
                }
                if (result != "replayed" || actual != active.Expected)
                {
                    string failure = result == "replayed" ? $"unexpected-state:{detail}:expected={active.Expected}" : $"{result}:{detail}";
                    CompleteCase("FAIL", result == "replayed" && active.Details != null ? $"{failure}|{active.Details()}" : failure);
                    if (fixtures != null)
                        return false;
                    End("previous-command-failed");
                    return true;
                }
                evidence.Add(detail + FormattableString.Invariant(
                    $":rng={map.AsyncTime().randState:X16}:ids={Find.UniqueIDsManager.nextThingID},{Find.UniqueIDsManager.nextJobID}"));
                if (active.Details != null)
                    evidence.Add(active.Details());
                if (replayId >= 0) caseCommands.Add(replayId);
                if (active.ObservedSimulation != null)
                    caseCommands.Add(WireCommandId(active.ObservedSimulation));
                active = null;
            }

            if (prepared == null)
            {
                if (HskQuicktestResumePlan.FailedSetup(ActiveCaseName, failedSetups) is { } setup)
                {
                    FinishCase("SKIP", $"setup-unavailable:{setup}");
                    return false;
                }
                if (isolationGroups.TryGetValue(ActiveCaseName, out var group) && failedIsolationGroups.Contains(group))
                {
                    FinishCase("SKIP", $"isolation-cleanup-failed:{group}");
                    return false;
                }
                if (fixtures != null)
                    sessionsBeforeCase = SessionManagers().SelectMany(manager => manager.AllSessions).ToHashSet();
                firstCaseCleanup = colonyCleanup.Count;
                try
                {
                    prepared = cases[caseIndex].Prepare(this);
                }
                finally
                {
                    for (int index = firstCaseCleanup; index < colonyCleanup.Count; index++)
                        colonyCleanupOwners[index] = cases[caseIndex].Name;
                }
            }
            if (prepared.Reason != null)
            {
                CompleteCase("SKIP", prepared.Reason);
                return false;
            }
            if (prepared.Steps.Count == 0)
            {
                CompleteCase("PASS", $"thing={prepared.ThingId}|{string.Join("|", evidence)}");
                return false;
            }

            StartStep(prepared.Steps.Dequeue());
            return false;
        }

        private bool awaitingDispatch;

        private void StartStep(Step step)
        {
            active = step;
            replayId = -1;
            probe = new HskScenarioReplay(TickPatch.Timer, step.Player);
            awaitingDispatch = Multiplayer.session.playerId == step.Player && step.DispatchWhen != null;
            if (Multiplayer.session.playerId == step.Player && !awaitingDispatch)
                QueueDispatch(step);
        }

        private void QueueDispatch(Step step)
        {
            awaitingDispatch = false;
            OnMainThread.Enqueue(() => Dispatch(step));
        }

        private void Dispatch(Step step)
        {
            if (current != this || active != step || Multiplayer.session?.desynced != false)
                return;
            if (!Multiplayer.ShouldSync || Multiplayer.GhostMode || Find.CurrentMap != map || !MapPaused)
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

        private bool MapPaused => (Multiplayer.GameComp.asyncTime ? (ITickable)map.AsyncTime() : Multiplayer.AsyncWorldTime)
            .DesiredTimeSpeed == TimeSpeed.Paused;

        public void Observe(ScheduledCommand command, MemberInfo entry, object target, int id = -1)
        {
            if (active != null && active.Entry.Equals(entry))
            {
                replayId = id;
                bool correctTarget = active.TargetMatches?.Invoke(target) ?? (active.Target switch
                {
                    IntVec3 cell => target is IntVec3 actual && cell == actual,
                    Type reconstructed => target?.GetType() == reconstructed,
                    _ => ReferenceEquals(active.Target, target),
                });
                probe.Observe(command.playerId, command.ticks, correctTarget);
            }
            fixtures?.Observe(command, entry, target);
        }

        public void ObserveField(ScheduledCommand command, SyncField handler, object target)
        {
            if (active != null && (active.FieldHandler == handler ||
                active.FieldHandler == null && active.Entry is FieldInfo field && IsDirectField(handler, field)))
                Observe(command, active.Entry, target, handler.syncId);
        }

        public void ObserveAction(ScheduledCommand command)
        {
            if (active?.ActionHandler is not { } handler || command.type != CommandType.Sync ||
                command.data.Length < sizeof(int) || BitConverter.ToInt32(command.data, 0) != handler.syncId)
                return;
            Observe(command, active.Entry, null, handler.syncId);
        }

        public void End(string reason)
        {
            while (caseIndex < cases.Length)
                FinishCase("SKIP", reason);
        }

        public void Close(string reason, bool desynced)
        {
            if (desynced && haul != null && !liveReported)
                ReportLive("FAIL", reason);
            End(reason);
            if (!liveReported)
                ReportLive("SKIP", reason);
            fixtures?.End(reason, desynced ? "FAIL" : "SKIP", report);
        }

        public bool AdvanceLive(int elapsed, bool timedOut)
        {
            if (fixtures != null && HskFullQuicktest.Retained.Contains(HskHaulScenario.LiveName))
                liveReported = true;
            if (haul != null && !liveReported)
            {
                var (status, details) = haul.Sample(elapsed, timedOut);
                if (status != null)
                    ReportLive(status, details);
            }
            bool ready;
            try
            {
                if (fixtures != null && !liveDependenciesChecked)
                {
                    foreach (var name in HskFullGameplay.LiveNames)
                        if (!HskFullQuicktest.Retained.Contains(name) && HskQuicktestResumePlan.FailedSetup(name, failedSetups) is { } setup)
                            fixtures.SkipLive(name, $"setup-unavailable:{setup}", report);
                    liveDependenciesChecked = true;
                }
                ready = fixtures?.Advance(players.Length == 2 ? players[1] : -1, timedOut, haul == null || liveReported, report) ?? true;
            }
            catch (Exception exception)
            {
                Log.Error($"HSK live command scenarios: {exception}");
                fixtures?.End(exception.GetType().Name, "FAIL", report);
                ready = true;
            }
            return ready && (haul == null || liveReported);
        }

        private void ReportLive(string status, string details)
        {
            liveReported = true;
            report(HskHaulScenario.LiveName, status, details);
        }

        private void FinishCase(string status, string details)
        {
            var name = cases[caseIndex++].Name;
            if (sessionsBeforeCase != null)
            {
                foreach (var session in SessionManagers().SelectMany(manager => manager.AllSessions))
                    if (session.IsCurrentlyPausing(map) && !sessionsBeforeCase.Contains(session))
                        leakedSessions.Add(session);
                sessionsBeforeCase = null;
            }
            if (status == "PASS")
                foreach (int id in caseCommands) assertedCommands[id] = name;
            else
                failedSetups.Add(name);
            caseCommands.Clear();
            if (caseIndex == cases.Length)
                WriteCoverage();
            if (name == "ce-rifle-unload-reload") fixtures.RifleReloadOrdered = status == "PASS";
            if (name == "ce-melee-attack-order") fixtures.MeleeAttackOrdered = status == "PASS";
            report(name, status, details);
            if (name == HskHaulScenario.CommandName && status != "PASS" && !liveReported)
                ReportLive("SKIP", status == "SKIP" ? details : "haul-order-failed");
            active = null;
            prepared = null;
            evidence.Clear();
        }

        private IEnumerable<SessionManager> SessionManagers()
        {
            yield return map.MpComp().sessionManager;
            yield return Multiplayer.WorldComp.sessionManager;
        }

        private Prepared SessionCleanup()
        {
            var sessions = SessionManagers().SelectMany(manager => manager.AllSessions)
                .Where(leakedSessions.Contains).Select(session => session.GetType().Name).ToArray();
            string before = string.Join(",", PendingCleanup());
            if (before.Length == 0) return new Prepared(new Queue<Step>(), -1);
            string remaining = null;
            var cleanup = SessionFixtureStep(SessionFixtureAction.CloseLeakedSessions,
                () => ((remaining = string.Join(",", PendingCleanup())).Length == 0).ToString(), "True")
                with { Details = () => $"cleanup={before}|sessions={string.Join(",", sessions)}|remaining={remaining}|corpse-copy={fixtures.UnnaturalCorpseCopy?.thingIDNumber}" };
            return new Prepared(new Queue<Step>(new[] { cleanup }), -1);
        }

        private IEnumerable<string> PendingCleanup()
        {
            if (OrderFixture("mp-dlc-portal") is MapPortal { Spawned: true }) yield return "map-portal";
            if (SessionManagers().SelectMany(manager => manager.AllSessions).Any(leakedSessions.Contains)) yield return "sessions";
            var seed = OrderFixture("mp-dlc-plantable")?.TryGetComp<CompPlantable>();
            if (seed?.PlantCells.Count > 0) yield return "plant-cells";
            foreach (var scenario in PendingColonyCleanup()) yield return $"colony-state:{scenario}";
            if (SpawnedSettingGuests().Any()) yield return "setting-guests";
            if (ActiveDlcSettingFixtures().Any()) yield return "dlc-setting-fixtures";
            if (HasStabilizationFixture()) yield return "stabilization-fixture";
            if (ActiveMapActionFixtures().Any()) yield return "map-action-fixtures";
            if (ActiveCargoFixtures().Any()) yield return "cargo-fixtures";
            if (ActiveDeviceFixtures().Any()) yield return "device-fixtures";
            if (ActiveFacilityActionFixtures().Any()) yield return "facility-fixtures";
            if (FacilityGrowingZone != null) yield return "growing-zone";
            if (ActivePawnOrderFixtures().Any()) yield return "pawn-order-fixtures";
            if (ActiveColonyControlFixtures().Any()) yield return "colony-control-fixtures";
            if (ActiveCeOrderFixtures().Any()) yield return "ce-order-fixtures";
            if (DetachedCorpseCopy() is { } copy && PawnSaveTables().Any(table => table.Contains(copy)))
                yield return "detached-corpse-copy";
        }

        private Pawn DetachedCorpseCopy() => fixtures.UnnaturalCorpseCopy is { Spawned: false, holdingOwner: null } copy &&
            !Find.WorldPawns.Contains(copy) ? copy : null;

        internal void CloseLeakedSessions()
        {
            if (OrderFixture("mp-dlc-portal") is MapPortal { Spawned: true })
                SetRitualFixture(fixtures, map, SessionFixtureAction.ClearPortal);
            OrderFixture("mp-dlc-plantable")?.TryGetComp<CompPlantable>()?.PlantCells.Clear();
            if (fixtures.CeStabilizeInjury is { } injury)
            {
                HskFullGameplay.StopFixtureJob(OrderFixture("ce-orders-worker") as Pawn);
                HskFullGameplay.StopFixtureJob(injury.pawn);
                if (HasStabilizationFixture())
                    injury.pawn.health.RemoveHediff(injury);
                fixtures.CeStabilizeInjury = null;
            }
            foreach (var cleanup in colonyCleanup)
                if (cleanup.Pending())
                    cleanup.Restore();
            foreach (var pawn in SpawnedSettingGuests().ToArray())
                pawn.Destroy(DestroyMode.Vanish);
            foreach (var thing in ActiveDlcSettingFixtures().OrderByDescending(thing => thing.thingIDNumber).ToArray())
                if (!thing.Destroyed) thing.Destroy(DestroyMode.Vanish);
            var actions = ActiveMapActionFixtures().Concat(ActiveCargoFixtures()).Concat(ActiveDeviceFixtures())
                .Concat(ActiveFacilityActionFixtures()).Concat(ActivePawnOrderFixtures()).Concat(ActiveColonyControlFixtures())
                .Concat(ActiveCeOrderFixtures())
                .OrderByDescending(thing => thing.thingIDNumber).ToArray();
            foreach (var pawn in actions.OfType<Pawn>().Where(pawn => pawn.Spawned))
                HskFullGameplay.StopFixtureJob(pawn);
            FacilityGrowingZone?.Delete();
            foreach (var thing in actions)
                HskCommandFixtures.DestroyFullFixture(thing);
            if (DetachedCorpseCopy() is { } copy)
                HskFixtureCleanup.ForgetPawn(PawnSaveTables(), copy);
            foreach (var manager in SessionManagers())
                foreach (var session in manager.AllSessions.Where(leakedSessions.Contains).ToArray())
                    CloseSession(manager, session);
        }

        private static void CloseSession(SessionManager manager, Session session)
        {
            switch (session)
            {
                case CaravanFormingSession forming: forming.Cancel(); break;
                case CaravanSplittingSession splitting: splitting.CancelSplittingSession(); break;
                default: manager.RemoveSession(session); break;
            }
        }

        private bool HasStabilizationFixture() => fixtures.CeStabilizeInjury is { } injury &&
            injury.pawn.health.hediffSet.hediffs.Contains(injury);

        private Prepared PrepareHaul()
        {
            string reason = null;
            haul = fixtures?.Haul ?? HskHaulScenario.FromFixture(map, out reason);
            if (haul == null)
                return Prepared.Skip(reason);

            var entry = AccessTools.DeclaredMethod(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.TryTakeOrderedJobPrioritizedWork));
            RequireRegistration(entry);
            var step = new Step(players[1], haul.Tracker, entry, haul.ResolveOrder, haul.ReadOrder, "started", haul.OrderEvidence);
            return new Prepared(new Queue<Step>(new[] { step }), haul.ThingId);
        }

        private Prepared PrepareContainerOpen()
        {
            var crate = fixtures.Crate;
            var order = PrepareOrderedJob(crate, fixtures.Opener, JobDefOf.Open, DesignationDefOf.Open);
            var steps = new Queue<Step>();
            steps.Enqueue(DesignationStep(crate, new Designator_Open(), DesignationDefOf.Open));
            foreach (var step in order.Steps)
                steps.Enqueue(step);
            return new Prepared(steps, crate.thingIDNumber);
        }

        private Prepared PrepareOrderedJob(Thing target, Pawn pawn, JobDef job, DesignationDef designation = null)
        {
            var entry = AccessTools.DeclaredMethod(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.TryTakeOrderedJob));
            RequireRegistration(entry);
            Action Control() => () => pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(job, target), JobTag.Misc);
            string Read() => designation != null && map.designationManager.DesignationOn(target, designation) == null
                ? "missing-designation" : pawn.CurJob is { } current && current.def == job && current.targetA.Thing == target &&
                current.playerForced ? "started" : "missing-forced-job";
            var step = new Step(players[1], pawn.jobs, entry, Control, Read, "started");
            return new Prepared(new Queue<Step>(new[] { step }), target.thingIDNumber);
        }

        private Prepared PrepareSalvageDesignation()
        {
            var wreck = fixtures.Wreck;
            var step = DesignationStep(wreck, new Designator_Deconstruct(), DesignationDefOf.Deconstruct);
            return new Prepared(new Queue<Step>(new[] { step }), wreck.thingIDNumber);
        }

        private Step DesignationStep(Thing target, Designator designator, DesignationDef designation)
        {
            Action Control() => designator.CanDesignateThing(target).Accepted ? () => designator.DesignateThing(target) : null;
            string Read() => map.designationManager.DesignationOn(target, designation) == null ? "clear" : "marked";
            return new Step(players[0], target, designator.GetType(), Control, Read, "marked");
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

        private IEnumerable<Building> PlayerTurrets() => fixtures != null ? new[] { fixtures.Turret } : map.listerThings.AllThings.OfType<Building>()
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

        private Prepared PrepareCategoryOrder(string defName, Rot4 rotation)
        {
            if (players.Any(player => Multiplayer.GameComp.playerData.GetValueOrDefault(player)?.godMode == true))
                return Prepared.Skip("disable-god-mode-on-both-peers");
            var def = DefDatabase<ThingDef>.GetNamed(defName);
            var category = AccessTools.TypeByName("ArchitectSense.Designator_SubCategory");
            if (category == null) return Prepared.Skip("architectsense-unavailable");
            var items = AccessTools.Field(category, "SubDesignators");
            var build = DefDatabase<DesignationCategoryDef>.AllDefs.SelectMany(c => c.AllResolvedDesignators)
                .Where(category.IsInstanceOfType).SelectMany(c => ((IEnumerable)items.GetValue(c)).Cast<Designator_Build>())
                .First(d => d.PlacingDef == def && d.GetType().FullName == "ArchitectSense.Designator_SubCategoryItem");
            var cancel = new Designator_Cancel();
            bool CanPlace(IntVec3 c) => GenAdj.OccupiedRect(c, rotation, def.Size).All(p => p.InBounds(map)
                && !p.Fogged(map) && !p.GetThingList(map).Any() && !cancel.CanDesignateCell(p).Accepted)
                && GenConstruct.CanPlaceBlueprintAt(def, c, rotation, map).Accepted;
            var cell = GenRadial.RadialCellsAround(fixtures.Wreck.Position, 24f, false)
                .FirstOrFallback(CanPlace, IntVec3.Invalid);
            if (!cell.IsValid) return Prepared.Skip("no-empty-build-site");
            Blueprint_Build[] Plans() => cell.GetThingList(map).OfType<Blueprint_Build>().ToArray();
            string State() => string.Join(",", Plans().Select(b =>
                $"{b.def.entityDefToBuild.defName}/{b.Rotation.AsInt}/{b.stuffToUse?.defName ?? "-"}"));
            void Place()
            {
                var previous = build.placingRot;
                try
                {
                    build.placingRot = rotation;
                    if (build.CanDesignateCell(cell).Accepted) build.DesignateSingleCell(cell);
                }
                finally { build.placingRot = previous; }
            }
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[1], cell, typeof(Designator_Build), () => Place, State,
                    $"{defName}/{rotation.AsInt}/-", () => $"blueprint={Plans().Single().thingIDNumber}@{cell}"),
                new Step(players[0], cell, typeof(Designator_Cancel), () => cancel.CanDesignateCell(cell).Accepted
                    ? () => cancel.DesignateSingleCell(cell) : null, State, ""),
            }), fixtures.Wreck.thingIDNumber);
        }

        private Prepared PrepareWreck()
        {
            if (players.Any(player => Multiplayer.GameComp.playerData.GetValueOrDefault(player)?.godMode == true))
                return Prepared.Skip("disable-god-mode-on-both-peers");
            var manager = map.designationManager;
            var wreck = fixtures?.Wreck ?? map.listerThings.AllThings.OfType<Building>()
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
            current?.Observe(command, handler.method, target, handler.syncId);
    }

    internal static void ObserveField(SyncField handler, object target)
    {
        if (replaying is { type: CommandType.Sync } command)
            current?.ObserveField(command, handler, target);
    }

    private static bool IsDirectField(SyncField handler, FieldInfo field) =>
        handler.indexType == null && (field.IsStatic
            ? handler.targetType == null && handler.memberPath == $"//{field.DeclaringType}/{field.Name}"
            : handler.targetType == field.DeclaringType &&
              (handler.memberPath == $"{handler.targetType}/{field.Name}" ||
               handler.memberPath == $"{handler.targetType}//{field.Name}"));

    internal static void ObserveDesignator(Designator designator, Thing target)
    {
        if (replaying is { type: CommandType.Designator } command)
            current?.Observe(command, designator.GetType(), target);
    }

    internal static void ObserveCell(Designator designator, IntVec3 cell)
    {
        if (replaying is { type: CommandType.Designator } command)
            current?.Observe(command, designator.GetType(), cell);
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
        static void Postfix(ScheduledCommand cmd) => current?.ObserveAction(cmd);
    }
}
