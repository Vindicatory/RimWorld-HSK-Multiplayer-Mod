using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Desyncs;

[HarmonyPatch]
internal static class HskCeReloadDiagnostics
{
    private const int MaxLines = 96;
    private static readonly Type ammoUser = AccessTools.TypeByName("CombatExtended.CompAmmoUser");
    private static readonly Type inventoryType = AccessTools.TypeByName("CombatExtended.CompInventory");
    private static readonly PropertyInfo wielder = ammoUser == null ? null : AccessTools.Property(ammoUser, "Wielder");
    private static readonly PropertyInfo inventory = ammoUser == null ? null : AccessTools.Property(ammoUser, "CompInventory");
    private static readonly PropertyInfo magazine = ammoUser == null ? null : AccessTools.Property(ammoUser, "CurMagCount");
    private static readonly PropertyInfo currentAmmo = ammoUser == null ? null : AccessTools.Property(ammoUser, "CurrentAmmo");
    private static readonly PropertyInfo selectedAmmo = ammoUser == null ? null : AccessTools.Property(ammoUser, "SelectedAmmo");
    private static readonly FieldInfo cachedMelee = inventoryType == null ? null : AccessTools.Field(inventoryType, "meleeWeaponListCached");
    private static readonly FieldInfo cachedRanged = inventoryType == null ? null : AccessTools.Field(inventoryType, "rangedWeaponListCached");
    private static readonly FieldInfo cachedAmmo = inventoryType == null ? null : AccessTools.Field(inventoryType, "ammoListCached");

    static bool Prepare() => ammoUser != null;

    static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (string name in new[] { "TryStartReload", "DoOutOfAmmoAction" })
            if (AccessTools.DeclaredMethod(ammoUser, name, Type.EmptyTypes) is { } method)
                yield return method;
    }

    [HarmonyPriority(Priority.First)]
    static void Prefix(ThingComp __instance, MethodBase __originalMethod) =>
        Record(__instance, __originalMethod.Name, "before");

    static void Postfix(ThingComp __instance, MethodBase __originalMethod) =>
        Record(__instance, __originalMethod.Name, "after");

    private static void Record(ThingComp comp, string method, string phase)
    {
        var sync = Multiplayer.game?.sync;
        if (sync?.ShouldCollect != true || sync.currentOpinion is not { } opinion ||
            (Multiplayer.GameComp?.debugMode != true && !DeferredStackTracing.ShouldAddStackTraceForDesyncLog()))
            return;

        try
        {
            var pawn = wielder?.GetValue(comp) as Pawn;
            var cache = pawn != null ? inventory?.GetValue(comp) : null;
            var job = pawn?.CurJob;
            var state = $"pawn={pawn?.thingIDNumber ?? -1} gun={Describe(comp.parent)} mag={magazine?.GetValue(comp)} ammo={(currentAmmo?.GetValue(comp) as ThingDef)?.defName}/{(selectedAmmo?.GetValue(comp) as ThingDef)?.defName}";
            var outcome = $"job={job?.def?.defName}#{job?.loadID} target={Describe(job?.targetA.Thing)} god={DebugSettings.godMode} nextJob={Find.UniqueIDsManager.nextJobID} rng={Rand.StateCompressed}";
            var items = $"live=[{Items(pawn?.inventory?.innerContainer)}] cachedRanged=[{Items(Read(cachedRanged, cache))}] cachedMelee=[{Items(Read(cachedMelee, cache))}] cachedAmmo=[{Items(Read(cachedAmmo, cache))}]";
            var records = opinion.ceReloadChecks ??= new List<string>();
            if (records.Count == MaxLines)
                records.RemoveAt(0);
            records.Add($"tick={TickPatch.Timer} {method}/{phase} {state} {outcome} {items}");
        }
        catch (Exception exception)
        {
            Log.WarningOnce($"HSK Lab could not capture Combat Extended reload state: {exception}", 64782149);
        }
    }

    private static IEnumerable<Thing> Read(FieldInfo field, object cache) =>
        cache == null ? null : field?.GetValue(cache) as IEnumerable<Thing>;

    private static string Describe(Thing thing) => thing == null ? "-" : $"{thing.def?.defName}#{thing.thingIDNumber}x{thing.stackCount}";

    private static string Items(IEnumerable<Thing> things) =>
        things == null ? "-" : string.Join(",", things.Take(48).Select(Describe));

    internal static string Format(List<string> records) => records is { Count: > 0 }
        ? "\n\n=== Combat Extended reload decisions ===\n" + string.Join("\n", records)
        : string.Empty;
}
