using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace Multiplayer.Client.Patches;

internal static class HskIngestionTaleRules
{
    internal static bool IsColonist(bool playerFaction, bool humanlike, bool mutant, bool secureOrNotSlave) =>
        playerFaction && humanlike && !mutant && secureOrNotSlave;

    internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions, MethodInfo colonist,
        MethodInfo record, MethodInfo sharedColonist, MethodInfo sharedRecord)
    {
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(colonist))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = sharedColonist;
            }
            else if (instruction.Calls(record))
                instruction.operand = sharedRecord;
            yield return instruction;
        }
    }
}
