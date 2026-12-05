using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskSkyAiWarmup
{
    private static readonly System.Type stancePatch = AccessTools.TypeByName("SkyMind.Patch_Stance_Warmup_StanceTick");
    private static readonly FieldInfo used = stancePatch == null ? null : AccessTools.DeclaredField(stancePatch, "used");
    private static readonly AccessTools.FieldRef<bool> usedFlag = used?.IsStatic == true && used.FieldType == typeof(bool)
        ? AccessTools.StaticFieldRefAccess<bool>(used)
        : null;

    static bool Prepare() => usedFlag != null && TargetMethod() != null;
    static MethodBase TargetMethod() => stancePatch == null ? null : AccessTools.DeclaredMethod(stancePatch, "Postfix");

    static bool Prefix(ref Stance_Warmup __0)
    {
        if (__0 == null) return false;
        var target = __0.focusTarg.Thing as Pawn;
        return target == null || (target.mindState != null && target.jobs != null);
    }

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var read = AccessTools.DeclaredMethod(typeof(HskSkyAiWarmup), nameof(ReadUsed));
        var write = AccessTools.DeclaredMethod(typeof(HskSkyAiWarmup), nameof(WriteUsed));
        foreach (var instruction in instructions)
        {
            if (Equals(instruction.operand, used) && (instruction.opcode == OpCodes.Ldsfld || instruction.opcode == OpCodes.Stsfld))
            {
                instruction.operand = instruction.opcode == OpCodes.Ldsfld ? read : write;
                instruction.opcode = OpCodes.Call;
            }
            yield return instruction;
        }
    }

    // Keep SkyAI's persisted target cooldown. A shared static latch can suppress a different pawn's warmup after a reload.
    private static bool SharedGame => Multiplayer.Client != null || Multiplayer.reloading;
    private static bool ReadUsed() => !SharedGame && usedFlag();

    private static void WriteUsed(bool value)
    {
        if (!SharedGame)
            usedFlag() = value;
    }
}
