using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Desyncs;

[HarmonyPatch]
internal static class TurretDiagnostics
{
    private static readonly Type turretType = AccessTools.TypeByName("CombatExtended.Building_TurretGunCE");
    private static readonly TurretFields fields = turretType != null ? new TurretFields(turretType) : null;
    private static readonly FieldInfo burstShots = AccessTools.Field(typeof(Verb), "burstShotsLeft");
    private static readonly FieldInfo nextShot = AccessTools.Field(typeof(Verb), "ticksToNextBurstShot");
    private static readonly Type fireModesType = turretType?.Assembly.GetType("CombatExtended.CompFireModes");
    private static readonly FieldInfo fireMode = fireModesType == null ? null : AccessTools.Field(fireModesType, "currentFireModeInt");

    // Samples are collected on the game thread and attached once Multiplayer has opened this tick's opinion.
    private static readonly TurretTraceBuffer pending = new();
    private static SyncCoordinator pendingOwner;
    private static int pendingMapId;
    private static int pendingTick;
    private static bool warned;

    static bool Prepare() => turretType != null;

    static IEnumerable<MethodBase> TargetMethods()
    {
        if (turretType == null)
            yield break;

        foreach (string name in new[] { "Tick", "TryStartShootSomething", "TryFindNewTarget", "BeginBurst", "BurstComplete" })
            if (AccessTools.DeclaredMethod(turretType, name) is { } method)
                yield return method;

        var multiVerbs = turretType.Assembly.GetType("CombatExtended.Building_Turret_MultiVerbs");
        if (multiVerbs != null && AccessTools.DeclaredMethod(multiVerbs, "TryFindNewTarget") is { } findMultiVerbTarget)
            yield return findMultiVerbTarget;
    }

    [HarmonyPriority(Priority.First)]
    static void Prefix(Building_Turret __instance, MethodBase __originalMethod)
    {
        var phase = __originalMethod.Name switch
        {
            "Tick" => TurretTracePhase.Tick,
            "TryStartShootSomething" => TurretTracePhase.TryStartShoot,
            "BeginBurst" => TurretTracePhase.BeginBurst,
            "BurstComplete" => TurretTracePhase.BurstComplete,
            _ when __originalMethod.DeclaringType == turretType => TurretTracePhase.FindTarget,
            _ => TurretTracePhase.FindMultiVerbTarget,
        };
        Capture(__instance, phase);
    }

    [HarmonyPatch(typeof(Verb), "TryCastNextBurstShot")]
    private static class BurstShot
    {
        static bool Prepare() => turretType != null;
        static void Prefix(Verb __instance) => CaptureBurst(__instance, TurretTracePhase.BeforeBurstShot);
        static void Postfix(Verb __instance) => CaptureBurst(__instance, TurretTracePhase.AfterBurstShot);

        private static void CaptureBurst(Verb verb, TurretTracePhase phase)
        {
            if (AsyncTimeComp.tickingMap != null && turretType.IsInstanceOfType(verb.caster))
                Capture((Building_Turret)verb.caster, phase, verb);
        }
    }

    private static void Capture(Building_Turret turret, TurretTracePhase phase, Verb verb = null)
    {
        var sync = Multiplayer.game?.sync;
        var map = AsyncTimeComp.tickingMap;
        if (map == null || sync?.ShouldCollect != true || Multiplayer.GameComp?.debugMode != true || !turret.Spawned)
            return;

        try
        {
            int tick = TickPatch.Timer;
            if (pendingOwner != sync || pendingMapId != map.uniqueID || pendingTick != tick)
            {
                pending.Clear();
                pendingOwner = sync;
                pendingMapId = map.uniqueID;
                pendingTick = tick;
            }

            TurretBurstState? burst = null;
            if (verb != null)
            {
                var modes = fireMode == null ? null : verb.EquipmentSource?.AllComps.Find(fireModesType.IsInstanceOfType);
                burst = new TurretBurstState(verb.state.ToString(), (int?)burstShots?.GetValue(verb) ?? -1,
                    (int?)nextShot?.GetValue(verb) ?? -1, modes == null ? "-" : fireMode?.GetValue(modes)?.ToString() ?? "-",
                    verb.castCompleteCallback != null);
            }
            var sample = new TurretTraceSample(tick, map.uniqueID, Find.TickManager.TicksGame, turret.thingIDNumber,
                turret.def.defName, phase, Rand.StateCompressed, fields.Capture(turret), burst);
            pending.Add(sample);
        }
        catch (Exception exception)
        {
            if (!warned)
            {
                warned = true;
                Log.Warning($"HSK Lab could not capture Combat Extended turret state: {exception}");
            }
        }
    }

    internal static void Commit(SyncCoordinator sync, int mapId, ClientSyncOpinion opinion)
    {
        if (pendingOwner != sync || pendingMapId != mapId || pendingTick != TickPatch.Timer)
            return;

        pending.MoveTo(opinion.turretTraces ??= new TurretTraceBuffer());
        pendingOwner = null;
    }

    private sealed class TurretFields
    {
        private readonly FieldInfo target;
        private readonly FieldInfo forcedTarget;
        private readonly FieldInfo warmup;
        private readonly FieldInfo cooldown;
        private readonly FieldInfo holdFire;
        private readonly FieldInfo reloading;
        private readonly FieldInfo mannable;
        private readonly FieldInfo ammoComp;
        private readonly FieldInfo ammoCount;
        private readonly FieldInfo top;

        private static readonly FieldInfo lastManTick = AccessTools.Field(typeof(CompMannable), "lastManTick");
        private static readonly FieldInfo idleDelay = AccessTools.Field(typeof(TurretTop), "ticksUntilIdleTurn");
        private static readonly FieldInfo idleTurnTicks = AccessTools.Field(typeof(TurretTop), "idleTurnTicksLeft");
        private static readonly FieldInfo idleClockwise = AccessTools.Field(typeof(TurretTop), "idleTurnClockwise");

        public TurretFields(Type type)
        {
            target = AccessTools.Field(type, "currentTargetInt");
            forcedTarget = AccessTools.Field(type, "forcedTarget");
            warmup = AccessTools.Field(type, "burstWarmupTicksLeft");
            cooldown = AccessTools.Field(type, "burstCooldownTicksLeft");
            holdFire = AccessTools.Field(type, "holdFire");
            reloading = AccessTools.Field(type, "isReloading");
            mannable = AccessTools.Field(type, "mannableComp");
            ammoComp = AccessTools.Field(type, "compAmmo");
            ammoCount = ammoComp != null ? AccessTools.Field(ammoComp.FieldType, "curMagCountInt") : null;
            top = AccessTools.Field(type, "top");
        }

        public TurretTraceState Capture(Building_Turret turret)
        {
            var operatorComp = Read<CompMannable>(mannable, turret, null);
            var turretTop = Read<TurretTop>(top, turret, null);
            return new TurretTraceState(
                DescribeTarget(Read(target, turret, LocalTargetInfo.Invalid)),
                DescribeTarget(Read(forcedTarget, turret, LocalTargetInfo.Invalid)),
                operatorComp?.ManningPawn?.thingIDNumber ?? -1,
                Read(lastManTick, operatorComp, -1),
                Read(warmup, turret, -1),
                Read(cooldown, turret, -1),
                Read(holdFire, turret, false),
                Read(reloading, turret, false),
                Read(ammoCount, ammoComp?.GetValue(turret), -1),
                turretTop?.CurRotation ?? float.NaN,
                Read(idleDelay, turretTop, -1),
                Read(idleTurnTicks, turretTop, -1),
                Read(idleClockwise, turretTop, false));
        }

        private static TurretTraceTarget DescribeTarget(LocalTargetInfo value) =>
            new(value.IsValid, value.Thing?.thingIDNumber ?? -1, value.Cell.x, value.Cell.z);

        private static T Read<T>(FieldInfo field, object instance, T missing) =>
            field != null && instance != null && field.GetValue(instance) is T value ? value : missing;
    }
}
