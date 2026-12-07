using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace Multiplayer.Client.Persistent;

internal static class HskRitualWindowRouting
{
    internal static IEnumerable<CodeInstruction> RedirectAdd(IEnumerable<CodeInstruction> instructions,
        MethodInfo windowStackAdd, MethodInfo route)
    {
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(windowStackAdd))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = route;
            }
            yield return instruction;
        }
    }
}
