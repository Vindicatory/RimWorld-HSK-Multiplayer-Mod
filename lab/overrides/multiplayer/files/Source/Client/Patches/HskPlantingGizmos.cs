using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskPlantingGizmos
{
    private static readonly MethodInfo add = AccessTools.Method(typeof(List<IntVec3>), nameof(List<IntVec3>.Add));
    private static readonly MethodInfo clear = AccessTools.Method(typeof(List<IntVec3>), nameof(List<IntVec3>.Clear));
    private static readonly MethodInfo syncAdd = AccessTools.DeclaredMethod(typeof(SyncMethods), "CompPlantable_AddCell");
    private static readonly MethodInfo syncClear = AccessTools.DeclaredMethod(typeof(HskPlantingGizmos), nameof(ClearPlantingCells));

    static IEnumerable<MethodBase> TargetMethods()
    {
        var plantable = typeof(CompPlantable);
        yield return AccessTools.DeclaredMethod(plantable, "<CompGetGizmosExtra>b__8_0");
        yield return AccessTools.DeclaredMethod(plantable, "<BeginTargeting>b__9_0");
        yield return AccessTools.DeclaredMethod(AccessTools.Inner(plantable, "<>c__DisplayClass9_0"), "<BeginTargeting>b__3");
    }

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code, MethodBase __originalMethod)
    {
        foreach (var instruction in code)
        {
            if (!instruction.Calls(add) && !instruction.Calls(clear))
            {
                yield return instruction;
                continue;
            }

            bool adding = instruction.Calls(add);
            // The original list stays on the stack until the synchronized callback consumes the cell.
            yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
            if (__originalMethod.DeclaringType != typeof(CompPlantable))
                yield return new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(__originalMethod.DeclaringType, "<>4__this"));
            yield return new CodeInstruction(OpCodes.Call, adding ? syncAdd : syncClear);
            yield return new CodeInstruction(OpCodes.Pop);
        }
    }

    [SyncMethod]
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void ClearPlantingCells(CompPlantable plantable) => plantable?.PlantCells.Clear();
}
