using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskFuelSync
{
    private static readonly Type burner = AccessTools.TypeByName("SK.CompFueled");
    private static readonly FieldInfo currentFilter = burner == null ? null : AccessTools.Field(burner, "filterFuelCurrent");
    private static readonly PropertyInfo parentFilter = burner == null ? null : AccessTools.Property(burner, "FuelFilter");
    private static ISyncField targetLevel;
    private static ISyncField autoLevel;
    private static ISyncField searchRadius;

    internal static void Register()
    {
        if (burner == null) return;
        targetLevel = Sync.Field(typeof(CompRefuelable), "configuredTargetFuelLevel").SetBufferChanges();
        autoLevel = Sync.Field(burner, "configuredAutoRefuelLevel").SetBufferChanges();
        searchRadius = Sync.Field(burner, "ingredientSearchRadius").SetBufferChanges();

        // Core SK adds its own toggle, three debug actions and a copy-to-similar-buildings action.
        foreach (var method in AccessTools.GetDeclaredMethods(burner))
        {
            bool drop = method.Name == "DropFuel" && method.GetParameters().Length == 0;
            if (!drop && !(method.Name.StartsWith("<CompGetGizmosExtra>b__", StringComparison.Ordinal) &&
                method.ReturnType == typeof(void) && method.GetParameters().Length == 0)) continue;
            if (Sync.methodBaseToInternalId.ContainsKey(method)) continue;
            var handler = Sync.RegisterSyncMethod(method);
            if (method.Name.EndsWith("_2") || method.Name.EndsWith("_3") || method.Name.EndsWith("_4"))
                handler.SetDebugOnly();
        }
    }

    internal record FuelFilter(ThingComp Owner) : ThingFilterContext
    {
        public override ThingFilter Filter => (ThingFilter)currentFilter.GetValue(Owner);
        public override ThingFilter ParentFilter => (ThingFilter)parentFilter.GetValue(Owner);
    }

    [HarmonyPatch]
    internal static class FilterWindow
    {
        static MethodBase TargetMethod() => AccessTools.TypeByName("SK.Window_ThingFilter") is { } type
            ? AccessTools.DeclaredMethod(type, "DoWindowContents") : null;
        static bool Prepare() => burner != null && TargetMethod() != null;

        static void Prefix(ThingComp ___burner, out bool __state)
        {
            __state = false;
            if (!Multiplayer.ShouldSync || ___burner == null) return;
            ThingFilterMarkers.DrawnThingFilter = new FuelFilter(___burner);
            __state = true;
        }

        static void Finalizer(bool __state)
        {
            if (__state) ThingFilterMarkers.DrawnThingFilter = null;
        }
    }

    [HarmonyPatch]
    internal static class FuelTab
    {
        static MethodBase TargetMethod() => AccessTools.TypeByName("SK.ITab_Fuel") is { } type
            ? AccessTools.DeclaredMethod(type, "FillTab") : null;
        static bool Prepare() => burner != null && TargetMethod() != null;

        static void Prefix() => SyncFieldUtil.FieldWatchPrefix();
        static void Finalizer() => SyncFieldUtil.FieldWatchPostfix();

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var cleanup = AccessTools.DeclaredMethod(typeof(ThingFilter), nameof(ThingFilter.SetDisallowAll));
            var owner = AccessTools.Field(__originalMethod.DeclaringType, "burner");
            var watch = AccessTools.DeclaredMethod(typeof(FuelTab), nameof(BeginControls));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(cleanup))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                    yield return new CodeInstruction(OpCodes.Ldfld, owner);
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = watch;
                }
                yield return instruction;
            }
        }

        private static void BeginControls(ThingFilter filter, IEnumerable<ThingDef> excepted,
            IEnumerable<SpecialThingFilterDef> special, ThingComp owner)
        {
            // Opening the tab must never prune the saved filter on just the inspecting machine.
            if (Multiplayer.Client == null)
            {
                filter.SetDisallowAll(excepted, special);
                return;
            }
            targetLevel.Watch(owner);
            autoLevel.Watch(owner);
            searchRadius.Watch(owner);
        }
    }

    [HarmonyPatch]
    internal static class GroupSlider
    {
        static MethodBase TargetMethod() => AccessTools.TypeByName("SK.Command_SetTargetFuelLevel") is { } type
            ? Enumerable.SingleOrDefault(AccessTools.GetDeclaredMethods(type), method =>
                method.Name.StartsWith("<ProcessInput>b__", StringComparison.Ordinal) && method.ReturnType == typeof(void) &&
                method.GetParameters() is { Length: 1 } parameters && parameters[0].ParameterType == typeof(int)) : null;
        static bool Prepare() => burner != null && TargetMethod() != null;

        static void Prefix(IEnumerable ___refuelables)
        {
            SyncFieldUtil.FieldWatchPrefix();
            if (!Multiplayer.ShouldSync || ___refuelables == null) return;
            foreach (var owner in ___refuelables)
                targetLevel.Watch(owner);
        }

        static void Finalizer() => SyncFieldUtil.FieldWatchPostfix();
    }
}
