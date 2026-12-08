using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace Multiplayer.Client;

internal static class HskCeReloadPath
{
    internal static void RestoreSpawnCache(object loader, FieldInfo cache, IEnumerable<object> components)
    {
        if (cache.GetValue(loader) == null && components.FirstOrDefault(cache.FieldType.IsInstanceOfType) is { } ammo)
            cache.SetValue(loader, ammo);
    }

    internal static bool Rewrite(List<CodeInstruction> instructions, MethodInfo interactionCell, MethodInfo gotoCell,
        MethodInfo deferredGoto)
    {
        int index = instructions.FindIndex(instruction => instruction.Calls(interactionCell));
        if (index < 0)
            return false;
        var reads = instructions.Select((instruction, position) => (instruction, position))
            .Where(item => item.instruction.Calls(interactionCell)).Select(item => item.position).ToArray();
        if (reads.Length != 2)
            return false;
        int discarded = reads[0] + 1;
        int go = reads[1] + 2;
        if (go >= instructions.Count || instructions[discarded].opcode != OpCodes.Pop ||
            !instructions[go].Calls(gotoCell) || instructions[go - 1].opcode != OpCodes.Ldc_I4_1)
            return false;

        // Keep the stack and the toil order intact. The second read passes the live turret to the factory.
        instructions[reads[0]].opcode = OpCodes.Nop;
        instructions[reads[0]].operand = null;
        instructions[reads[1]].opcode = OpCodes.Nop;
        instructions[reads[1]].operand = null;
        instructions[go].opcode = OpCodes.Call;
        instructions[go].operand = deferredGoto;
        return true;
    }
}
