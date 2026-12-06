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
            if (Scribe.mode is not (LoadSaveMode.LoadingVars or LoadSaveMode.ResolvingCrossRefs))
                return true;

            // A pawn's faction reference may still be unresolved when its components read references.
            Scribe_References.Look(ref ___OriginMap, "OriginMap");
            return false;
        }
    }
}
