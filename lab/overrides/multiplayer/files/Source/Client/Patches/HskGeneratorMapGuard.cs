using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskGeneratorMapGuard
{
    static bool Prepare() => TargetMethods().Any();

    static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (string name in new[] { "SK.Building_XenonIonTurbine", "SK.Building_AntimatterReactor" })
            if (AccessTools.TypeByName(name) is { } generator &&
                AccessTools.DeclaredMethod(generator, nameof(ThingWithComps.Tick), Type.EmptyTypes) is { } tick)
                yield return tick;
    }

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator il)
    {
        var codes = instructions.ToList();
        var baseTick = AccessTools.Method(typeof(ThingWithComps), nameof(ThingWithComps.Tick), Type.EmptyTypes);
        int afterBase = codes.FindIndex(code => code.Calls(baseTick)) + 1;
        if (afterBase == 0 || afterBase == codes.Count)
            throw new InvalidOperationException("Core_SK's generator no longer starts with the expected component tick.");

        var resume = il.DefineLabel();
        var map = new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(codes[afterBase]).MoveBlocksFrom(codes[afterBase]);
        codes[afterBase].labels.Add(resume);
        codes.InsertRange(afterBase, new[]
        {
            map,
            CodeInstruction.Call(typeof(HskGeneratorMapGuard), nameof(HasMap)),
            new CodeInstruction(OpCodes.Brtrue, resume),
            new CodeInstruction(OpCodes.Ret),
        });
        return codes;
    }

    private static bool HasMap(Thing generator) => generator.Map != null;
}
