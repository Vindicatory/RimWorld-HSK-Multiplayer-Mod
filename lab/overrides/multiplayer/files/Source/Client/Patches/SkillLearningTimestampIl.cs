using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;

namespace Multiplayer.Client.Patches;

internal static class SkillLearningTimestampIl
{
    public static IEnumerable<CodeInstruction> ReserveDefaultLabel(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        var code = instructions.ToList();
        // Core_SK puts default(Label) on the first instruction without reserving it with DefineLabel.
        Label reserved = default;
        if (!code.Any(instruction => instruction.labels.Contains(reserved)))
            return code;

        Label replacement = generator.DefineLabel();
        foreach (var instruction in code)
        {
            int labelIndex = instruction.labels.IndexOf(reserved);
            if (labelIndex >= 0)
                instruction.labels[labelIndex] = replacement;

            if (instruction.operand is Label target && target.Equals(reserved))
                instruction.operand = replacement;
            else if (instruction.operand is Label[] targets && Array.IndexOf(targets, reserved) >= 0)
                instruction.operand = Array.ConvertAll(targets, label => label.Equals(reserved) ? replacement : label);
        }

        return code;
    }
}
