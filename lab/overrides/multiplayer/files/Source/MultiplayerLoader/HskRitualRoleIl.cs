using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace MultiplayerLoader;

internal static class HskRitualRoleIl
{
    internal static void ReplaceUiCache(MethodDefinition method, MethodReference snapshot)
    {
        var loads = method.Body.Instructions.Where(instruction => instruction.OpCode == OpCodes.Ldsfld &&
            instruction.Operand is FieldReference { Name: "rolesGroupedTmp" }).ToArray();
        if (loads.Length == 0)
            throw new InvalidOperationException("Could not find the ritual role widget's drawing cache.");

        // Capture the assignments once so every fallback in this command considers the same roles.
        var groups = new VariableDefinition(((FieldReference)loads[0].Operand).FieldType);
        method.Body.Variables.Add(groups);
        var il = method.Body.GetILProcessor();
        var first = method.Body.Instructions[0];
        il.InsertBefore(first, Instruction.Create(OpCodes.Ldarg_0));
        il.InsertBefore(first, Instruction.Create(OpCodes.Call, snapshot));
        il.InsertBefore(first, Instruction.Create(OpCodes.Stloc, groups));
        foreach (var load in loads)
        {
            load.OpCode = OpCodes.Ldloc;
            load.Operand = groups;
        }
    }
}
