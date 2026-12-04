using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using LudeonTK;
using Multiplayer.Client.AsyncTime;
using Multiplayer.Client.Desyncs;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskDesyncSmoke
{
    private const string Category = "HSK Multiplayer Lab";
    private const string AfterTicks = "after-ticks";
    private static Run pending;
    private static readonly MethodInfo deconstruct = AccessTools.DeclaredMethod(typeof(Building), "DeconstructibleBy", new[] { typeof(Faction) });
    private static readonly Type turretType = AccessTools.TypeByName("CombatExtended.Building_TurretGunCE");
    private static readonly Type modesType = turretType?.Assembly.GetType("CombatExtended.CompFireModes");
    private static readonly FieldInfo turretGun = turretType == null ? null : AccessTools.Field(turretType, "gunInt");
    private static readonly FieldInfo fireMode = modesType == null ? null : AccessTools.Field(modesType, "currentFireModeInt");

    private static readonly (string Name, Func<Map, Outcome> Read)[] checks =
    {
        ("pawns", PawnState),
        ("buildings", BuildingState),
        ("drug-policy", DrugPolicy),
        ("wreck-eligibility", Wrecks),
        ("turret-mode", Turrets),
    };

    private sealed record Run(Game Game, Map Map, int Start, TimeSpeed OriginalSpeed)
    {
        public List<Outcome> Results { get; } = new();
        public bool CommandsStarted { get; set; }
        public int LiveStart { get; set; } = -1;
        public int MapTick { get; set; }
    }

    private readonly record struct Outcome(string Status, string Evidence);

    [DebugAction(Category, "Run all desync tests", allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void Begin()
    {
        if (!Multiplayer.ExecutingCmds || Multiplayer.MapContext is not { } map || Multiplayer.GameComp?.debugMode != true)
        {
            Log.Message("HSK desync tests require a multiplayer debug session with a map open.");
            return;
        }

        if (pending != null || TickPatch.Simulating || Multiplayer.IsReplay)
            return;

        var mapTime = map.AsyncTime();
        var clock = Clock(mapTime);
        var run = new Run(Current.Game, map, TickPatch.Timer, clock.DesiredTimeSpeed);
        pending = run;
        Write(run, "begin", "RUNNING", string.Join(",", checks.Select(check => check.Name).Concat(HskCommandScenarios.Names).Append(AfterTicks)));
        foreach (var check in checks)
            Sample(run, check.Name, () => check.Read(map));

        HskCommandScenarios.Begin(map, (name, status, evidence) => Sample(run, name, () => new Outcome(status, evidence)));
        if (CanControlTime && clock.DesiredTimeSpeed != TimeSpeed.Paused)
            MpTimeControls.SendTimeChange(clock, TimeSpeed.Paused);
    }

    private static ITickable Clock(AsyncTimeComp mapTime) =>
        Multiplayer.GameComp.asyncTime ? mapTime : Multiplayer.AsyncWorldTime;

    private static bool CanControlTime => Multiplayer.LocalServer != null && !Multiplayer.GameComp.IsLowestWins;

    [HarmonyPatch(typeof(ConstantTicker), nameof(ConstantTicker.Tick))]
    private static class FinishOnTick
    {
        static void Postfix()
        {
            if (pending is not { } run)
                return;
            if (Current.Game != run.Game || !Find.Maps.Contains(run.Map))
            {
                Finish(() => Skip("map-unavailable"));
                return;
            }

            var mapTime = run.Map.AsyncTime();
            var clock = Clock(mapTime);
            if (run.LiveStart < 0)
            {
                if (!run.CommandsStarted && clock.DesiredTimeSpeed != TimeSpeed.Paused && TickPatch.Timer - run.Start < 180)
                    return;
                run.CommandsStarted = true;
                if (!HskCommandScenarios.Advance())
                    return;
                if (run.Results.Skip(checks.Length).Any(result => result.Status == "FAIL"))
                {
                    Finish(() => Skip("command-phase-failed"));
                    return;
                }

                run.LiveStart = TickPatch.Timer;
                run.MapTick = mapTime.mapTicks;
                if (CanControlTime && clock.DesiredTimeSpeed == TimeSpeed.Paused &&
                    mapTime.ActualRateMultiplier(TimeSpeed.Normal) > 0f)
                    MpTimeControls.SendTimeChange(clock, run.OriginalSpeed == TimeSpeed.Paused ? TimeSpeed.Normal : run.OriginalSpeed);
                return;
            }

            int elapsed = mapTime.mapTicks - run.MapTick;
            if (elapsed < 60 && TickPatch.Timer - run.LiveStart < 900)
                return;
            Finish(() => elapsed < 60 ? Skip("map-paused") : new Outcome("PASS",
                FormattableString.Invariant($"{mapTime.mapTicks}|{mapTime.randState:X16}|{Find.UniqueIDsManager.nextThingID}|{Find.UniqueIDsManager.nextJobID}|{PawnState(run.Map).Evidence}|{BuildingState(run.Map).Evidence}|{Turrets(run.Map).Evidence}")));
            if (CanControlTime && run.OriginalSpeed == TimeSpeed.Paused && clock.DesiredTimeSpeed == TimeSpeed.Normal)
                MpTimeControls.SendTimeChange(clock, TimeSpeed.Paused);
        }
    }

    [HarmonyPatch(typeof(SyncCoordinator), "HandleDesync")]
    private static class FinishOnDesync
    {
        static void Prefix() => Finish(() => new Outcome("FAIL", "multiplayer-desynced"));
    }

    [HarmonyPatch(typeof(Multiplayer), nameof(Multiplayer.StopMultiplayer))]
    private static class FinishOnDisconnect
    {
        static void Prefix() => Finish(() => Skip("session-ended"));
    }

    private static void Finish(Func<Outcome> read)
    {
        if (pending is not { } run)
            return;
        pending = null;
        HskCommandScenarios.End("run-ended");
        var final = Sample(run, AfterTicks, read);
        int passed = run.Results.Count(outcome => outcome.Status == "PASS");
        int failed = run.Results.Count(outcome => outcome.Status == "FAIL");
        int skipped = run.Results.Count - passed - failed;
        string status = failed > 0 ? "FAIL" : final.Status == "SKIP" ? "INCOMPLETE" : "PASS";
        Write(run, "summary", status, FormattableString.Invariant($"passed={passed},failed={failed},skipped={skipped}"));
    }

    private static Outcome PawnState(Map map) => Digest(map.mapPawns.AllPawnsSpawned.OrderBy(pawn => pawn.thingIDNumber)
        .Select(pawn => FormattableString.Invariant($"{pawn.thingIDNumber}|{pawn.Faction?.loadID}|{pawn.Position.x},{pawn.Position.z}|{pawn.CurJob?.def.defName}|{pawn.CurJob?.loadID}|{pawn.CurJob?.targetA.Thing?.thingIDNumber}")));

    private static Outcome BuildingState(Map map) => Digest(map.listerThings.AllThings.OfType<Building>().OrderBy(thing => thing.thingIDNumber)
        .Select(thing => FormattableString.Invariant($"{thing.thingIDNumber}|{thing.def.defName}|{thing.Faction?.loadID}|{thing.Position.x},{thing.Position.z}")));

    private static Outcome DrugPolicy(Map map)
    {
        var pawns = map.mapPawns.AllPawnsSpawned.Where(pawn => pawn.ideo?.Ideo?.PreceptsListForReading.Any(precept =>
            precept.def.comps?.Any(comp => comp is PreceptComp_UnwillingToDo_Chance) == true) == true)
            .OrderBy(pawn => pawn.thingIDNumber).Take(12).ToArray();
        if (pawns.Length == 0)
            return Skip("no-chance-precept");

        var results = new List<string>();
        foreach (var pawn in pawns)
            for (int seed = 1; seed <= 4; seed++)
            {
                var first = ReadPolicy(pawn, seed);
                var second = ReadPolicy(pawn, seed);
                if (first != second)
                    return new Outcome("FAIL", "drug-policy-history:" + pawn.thingIDNumber);
                if (first.Draws != 0)
                    results.Add(FormattableString.Invariant($"{pawn.thingIDNumber}|{seed}|{first.Restricted}|{first.Draws}"));
            }
        return results.Count == 0 ? Skip("chance-check-unreached") : Digest(results);
    }

    private static (bool Restricted, uint Draws) ReadPolicy(Pawn pawn, int seed)
    {
        Rand.PushState(seed);
        DeferredStackTracing.ignoreTraces++;
        try
        {
            bool restricted = pawn.IsTeetotaler();
            return (restricted, (uint)(Rand.StateCompressed >> 32));
        }
        finally
        {
            DeferredStackTracing.ignoreTraces--;
            Rand.PopState();
        }
    }

    private static Outcome Wrecks(Map map)
    {
        var wrecks = map.listerThings.AllThings.OfType<Building>()
            .Where(thing => thing.def.defName is "ShipWreckLanded" or "DropPodLanded").OrderBy(thing => thing.thingIDNumber).ToArray();
        if (wrecks.Length == 0)
            return Skip("no-hsk-wreck");
        if (deconstruct?.ReturnType != typeof(bool))
            return new Outcome("FAIL", "wreck-check-signature");
        var lines = new List<string>();
        foreach (var wreck in wrecks)
        {
            if (deconstruct.Invoke(wreck, new object[] { Faction.OfPlayer }) is not true)
                return new Outcome("FAIL", "wreck-ineligible:" + wreck.thingIDNumber);
            lines.Add(FormattableString.Invariant($"{wreck.thingIDNumber}|{wreck.Faction?.loadID}|eligible"));
        }
        return Digest(lines);
    }

    private static Outcome Turrets(Map map)
    {
        if (turretGun == null || fireMode == null)
            return Skip("ce-binding-unavailable");
        var turrets = map.listerThings.AllThings.Where(turretType.IsInstanceOfType).OrderBy(turret => turret.thingIDNumber).ToArray();
        if (turrets.Length == 0)
            return Skip("no-ce-turret");
        return Digest(turrets.Select(turret =>
        {
            var gun = turretGun.GetValue(turret) as ThingWithComps;
            var modes = gun?.AllComps.Find(modesType.IsInstanceOfType);
            return FormattableString.Invariant($"{turret.thingIDNumber}|{(modes == null ? "-" : fireMode.GetValue(modes))}");
        }));
    }

    private static Outcome Digest(IEnumerable<string> lines) => new("PASS", LoadTickReport.Hash(lines));
    private static Outcome Skip(string reason) => new("SKIP", reason);

    private static Outcome Sample(Run run, string check, Func<Outcome> read)
    {
        Outcome outcome;
        try
        {
            outcome = read();
        }
        catch (Exception exception)
        {
            outcome = new Outcome("FAIL", exception.GetType().Name);
            Log.Error($"HSK smoke {check}: {exception}");
        }
        run.Results.Add(outcome);
        Write(run, check, outcome.Status, outcome.Evidence);
        return outcome;
    }

    private static void Write(Run run, string name, string status, string evidence) =>
        Log.Message(FormattableString.Invariant($"HSK_SMOKE {run.Start}/{run.Map.uniqueID} {name} {status} {evidence}"));
}
