using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld.Planet;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskMineralMap
{
    static MethodBase TargetMethod() => AccessTools.TypeByName("Minerals.ThingDef_StaticMineral") is { } mineral
        ? AccessTools.DeclaredMethod(mineral, "mapSpawnProbFactor") : null;
    static bool Prepare() => TargetMethod() != null;

    // The stock catch block logs the source tile even on regular maps and then returns zero.
    // Preserve the original exception in that warning and let generation continue.
    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var source = AccessTools.Field(typeof(PocketMapParent), nameof(PocketMapParent.sourceMap));
        var tile = AccessTools.PropertyGetter(typeof(Verse.Map), nameof(Verse.Map.Tile));
        bool inCatch = false;
        for (int i = 0; i + 1 < code.Count; i++)
        {
            if (code[i].blocks.Any(b => b.blockType == ExceptionBlockType.BeginCatchBlock)) inCatch = true;
            if (inCatch && code[i].LoadsField(source) && code[i + 1].Calls(tile))
            {
                code[i].opcode = OpCodes.Nop;
                code[i].operand = null;
                code[i + 1].opcode = OpCodes.Call;
                code[i + 1].operand = AccessTools.DeclaredMethod(typeof(HskMineralMap), nameof(SourceTileForLog));
                break;
            }
        }
        return code;
    }

    private static int SourceTileForLog(PocketMapParent parent) => parent?.sourceMap?.Tile ?? -1;
}
