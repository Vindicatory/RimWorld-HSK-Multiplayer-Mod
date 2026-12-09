using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskPawnCompatibility
{
    [HarmonyPatch]
    internal static class SidearmsMemory
    {
        static bool Prepare() => TargetMethod() != null;
        static MethodBase TargetMethod() => AccessTools.TypeByName("SimpleSidearms.rimworld.CompSidearmMemory") is { } type
            ? AccessTools.DeclaredMethod(type, "GetMemoryCompForPawn", new[] { typeof(Pawn), typeof(bool) }) : null;

        private static bool LocalRead() => Multiplayer.InInterface;

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            foreach (var op in instructions)
            {
                yield return op;
                if (op.operand is not MethodInfo { Name: "TryGetComp", IsGenericMethod: true } lookup ||
                    lookup.ReturnType != TargetMethod().DeclaringType)
                    continue;

                // The HSK getter reconciles saved weapon preferences with the CE loadout after this lookup.
                // Local UI callers only need the component. Both peers reconcile it during simulation.
                var simulation = generator.DefineLabel();
                yield return CodeInstruction.Call(typeof(SidearmsMemory), nameof(LocalRead));
                yield return new CodeInstruction(OpCodes.Brfalse_S, simulation);
                yield return new CodeInstruction(OpCodes.Ret);
                yield return new CodeInstruction(OpCodes.Nop).WithLabels(simulation);
            }
        }
    }

    [HarmonyPatch]
    internal static class SidearmsWeaponOrder
    {
        static bool Prepare() => TargetMethod() != null;
        static MethodBase TargetMethod() => AccessTools.TypeByName("PeteTimesSix.SimpleSidearms.Extensions") is { } type
            ? AccessTools.DeclaredMethod(type, "GetCarriedWeapons", new[] { typeof(Pawn), typeof(bool), typeof(bool) }) : null;

        static void Postfix(Pawn __0, List<ThingWithComps> __result)
        {
            if ((!Multiplayer.reloading && (Multiplayer.Client == null || Multiplayer.InInterface)) ||
                __result.Count < 2 || __0?.inventory?.innerContainer is not { } contents)
                return;

            // Sidearms lists equipped weapons first, then scans the inventory in reverse insertion order.
            int first = __result.FindIndex(weapon => contents.Contains(weapon));
            if (first >= 0 && first + 1 < __result.Count)
                __result.Sort(first, __result.Count - first, ById);
        }

        private static readonly IComparer<ThingWithComps> ById = Comparer<ThingWithComps>.Create(
            (left, right) => left.thingIDNumber.CompareTo(right.thingIDNumber));
    }

    [HarmonyPatch]
    internal static class SidearmsGizmo
    {
        private static readonly MethodInfo First = SymbolExtensions.GetMethodInfo(
            () => Enumerable.First(Array.Empty<KeyValuePair<object, float>>()));
        private static readonly MethodInfo FirstOrOwner = AccessTools.DeclaredMethod(typeof(SidearmsGizmo), nameof(FirstPawnOrOwner));

        static bool Prepare() => TargetMethod() != null;

        static MethodBase TargetMethod()
        {
            var gizmo = AccessTools.TypeByName("SimpleSidearms.rimworld.Gizmo_SidearmsList");
            return gizmo == null ? null : Enumerable.FirstOrDefault(AccessTools.GetDeclaredConstructors(gizmo), constructor =>
                constructor.GetParameters() is { Length: 3 } parameters && parameters[0].ParameterType == typeof(Pawn) &&
                parameters[1].ParameterType == typeof(IEnumerable<ThingWithComps>));
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(First))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_1).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                    instruction.operand = FirstOrOwner;
                }
                yield return instruction;
            }
        }

        private static KeyValuePair<object, float> FirstPawnOrOwner(IEnumerable<KeyValuePair<object, float>> selection, Pawn owner)
        {
            var selected = selection.FirstOrDefault();
            return selected.Key is Pawn ? selected : new KeyValuePair<object, float>(owner, 0f);
        }
    }

    [HarmonyPatch]
    internal static class WorkbenchOriginMap
    {
        static bool Prepare() => TargetMethod() != null;

        static MethodBase TargetMethod()
        {
            var comp = AccessTools.TypeByName("ImprovedWorkbenches.CompPawnOriginalMap");
            return comp != null && AccessTools.Field(comp, "OriginMap")?.FieldType == typeof(Map)
                ? AccessTools.DeclaredMethod(comp, "PostExposeData") : null;
        }

        static bool Prefix(ref Map ___OriginMap)
        {
            if (Scribe.mode == LoadSaveMode.Saving && Multiplayer.Client != null &&
                ___OriginMap != null && !Find.Maps.Contains(___OriginMap))
            {
                Map missing = null;
                Scribe_References.Look(ref missing, "OriginMap");
                return false;
            }
            if (Scribe.mode is not (LoadSaveMode.LoadingVars or LoadSaveMode.ResolvingCrossRefs))
                return true;

            // A pawn's faction reference may still be unresolved when its components read references.
            Scribe_References.Look(ref ___OriginMap, "OriginMap");
            return false;
        }
    }
}
