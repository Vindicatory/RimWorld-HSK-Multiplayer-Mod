using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.API;

namespace Multiplayer.Client.Patches;

[HarmonyPatch(typeof(Sync), nameof(Sync.RegisterSyncField), typeof(FieldInfo), typeof(SyncFieldAttribute))]
internal static class HskStaticSyncFields
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var original = AccessTools.Method(typeof(Sync), nameof(Sync.Field), new[] { typeof(Type), typeof(string) });
        var replacement = AccessTools.DeclaredMethod(typeof(HskStaticSyncFields), nameof(Field));
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(original))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = replacement;
            }
            yield return instruction;
        }
    }

    private static SyncField Field(Type type, string name) =>
        AccessTools.Field(type, name)?.IsStatic == true
            ? Sync.Field(null, null, $"{type}/{name}")
            : Sync.Field(type, name);
}
