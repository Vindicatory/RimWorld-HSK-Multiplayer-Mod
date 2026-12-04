using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskDiseaseRandom
{
    private static readonly Type diseaseGiver = AccessTools.TypeByName("CommunicableDiseases.HediffGiver_CommunicateDisease");
    private static readonly ConstructorInfo defaultRandom = AccessTools.Constructor(typeof(Random), Type.EmptyTypes);
    private static readonly MethodInfo create = AccessTools.DeclaredMethod(typeof(HskDiseaseRandom), nameof(Create));

    static bool Prepare() => TargetMethods().Any();

    static IEnumerable<MethodBase> TargetMethods()
    {
        if (diseaseGiver == null)
            yield break;
        foreach (string name in new[] { "TryDropGerms", "TryInfectPawn" })
            if (AccessTools.DeclaredMethod(diseaseGiver, name) is { } method)
                yield return method;
    }

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var instruction in instructions)
        {
            if (instruction.opcode == OpCodes.Newobj && Equals(instruction.operand, defaultRandom))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = create;
            }
            yield return instruction;
        }
    }

    private static Random Create() => Multiplayer.Client != null || Multiplayer.reloading
        ? new Random(Rand.Int)
        : new Random();
}
