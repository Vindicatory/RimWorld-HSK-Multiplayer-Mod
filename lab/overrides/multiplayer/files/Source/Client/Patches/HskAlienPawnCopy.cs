using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskAlienPawnCopy
{
    internal const string ComponentTypeName = "AlienRace.AlienPartGenerator+AlienComp";

    private static bool Prepare() => TargetMethod() != null;

    private static MethodBase TargetMethod()
    {
        var type = AccessTools.TypeByName(ComponentTypeName);
        return type == null ? null : AccessTools.DeclaredMethod(type, "CopyAlienData");
    }

    internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
        var normalize = AccessTools.DeclaredMethod(typeof(HskAlienPawnCopy), nameof(EmptyIfMissing));
        foreach (var instruction in instructions)
        {
            yield return instruction;
            // Add-on data may still be absent when a pawn has never resolved its graphics.
            if (instruction.opcode == OpCodes.Ldfld && instruction.operand is FieldInfo field &&
                field.DeclaringType == __originalMethod.DeclaringType && field.Name is "addonVariants" or "addonColors" &&
                field.FieldType.IsGenericType && field.FieldType.GetGenericTypeDefinition() == typeof(List<>))
                yield return new CodeInstruction(OpCodes.Call, normalize.MakeGenericMethod(field.FieldType.GetGenericArguments()));
        }
    }

    private static List<T> EmptyIfMissing<T>(List<T> values) => values ?? new List<T>();
}
