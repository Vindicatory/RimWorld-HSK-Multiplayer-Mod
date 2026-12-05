using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskCeExplosionCheckpoint
{
    private static readonly Type ExplosionType = AccessTools.TypeByName("CombatExtended.ExplosionCE");
    private static readonly HashSet<string> InheritedLabels = new() {
        "startTick", "cellsToAffect", "damagedThings", "addedCellsAffectedOnlyByDamage"
    };
    static bool Prepare() => ExplosionType != null && TargetMethod() != null;
    static MethodBase TargetMethod() => AccessTools.DeclaredMethod(ExplosionType, "ExposeData");

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var body = instructions.ToList();
        for (int i = 0; i < body.Count; i++)
        {
            var op = body[i];
            if (op.opcode == OpCodes.Call && op.operand is MethodInfo method && method.Name == "Look" &&
                (method.DeclaringType == typeof(Scribe_Values) || method.DeclaringType == typeof(Scribe_Collections)) &&
                UsesInheritedLabel(body, i))
            {
                // The base method already scribes this field, including cross-reference registration.
                for (int n = 0; n < method.GetParameters().Length; n++)
                    yield return n == 0 ? new CodeInstruction(OpCodes.Pop).MoveLabelsFrom(op) : new CodeInstruction(OpCodes.Pop);
            }
            else yield return op;
        }
    }

    private static bool UsesInheritedLabel(List<CodeInstruction> body, int call)
    {
        for (int i = call - 1; i > 0 && i >= call - 8; i--)
        {
            if (body[i].opcode == OpCodes.Ldstr)
                return body[i].operand is string label && InheritedLabels.Contains(label) &&
                    body[i - 1].opcode == OpCodes.Ldflda && body[i - 1].operand is FieldInfo field &&
                    field.Name == label && field.DeclaringType == ExplosionType.BaseType;
        }
        return false;
    }

    static void Postfix(ref float ___height, ref bool ___radiusChange, ref bool ___toBeMerged)
    {
        Scribe_Values.Look(ref ___height, "hskCeExplosionHeight", 0f);
        Scribe_Values.Look(ref ___radiusChange, "hskCeExplosionRadiusChange", false);
        Scribe_Values.Look(ref ___toBeMerged, "hskCeExplosionMerged", false);
    }
}
