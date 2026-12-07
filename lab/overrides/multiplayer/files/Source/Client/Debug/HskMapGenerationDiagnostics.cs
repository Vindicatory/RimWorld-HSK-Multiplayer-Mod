using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.Client.Util;
using RimWorld.Planet;
using Verse;

namespace Multiplayer.Client;

internal static class HskMapGenerationDiagnostics
{
    private readonly record struct Ids(int Things, int Jobs)
    {
        internal static Ids Read() => new(Find.UniqueIDsManager.nextThingID, Find.UniqueIDsManager.nextJobID);
    }

    private static bool Enabled => HskFullQuicktest.Active && Multiplayer.Client != null;

    private static void Write(int tile, string stage, Ids before)
    {
        var after = Ids.Read();
        MpLog.Log($"HSK_MAP_GEN tile={tile} stage={stage} " +
            $"thing={before.Things}->{after.Things} job={before.Jobs}->{after.Jobs}");
    }

    [HarmonyPatch(typeof(MapGenerator), nameof(MapGenerator.GenerateMap))]
    private static class MapScope
    {
        private static void Prefix(out Ids? __state) => __state = Enabled ? Ids.Read() : null;

        private static void Finalizer(MapParent parent, Ids? __state)
        {
            if (__state is { } before)
                Write(parent?.Tile ?? -1, "map/end", before);
        }
    }

    [HarmonyPatch(typeof(MapGenerator), nameof(MapGenerator.GenerateContentsIntoMap))]
    private static class Steps
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var generate = AccessTools.Method(typeof(GenStep), nameof(GenStep.Generate));
            var traced = AccessTools.Method(typeof(Steps), nameof(Generate));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(generate))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = traced;
                }
                yield return instruction;
            }
        }

        private static void Generate(GenStep step, Map map, GenStepParams parameters)
        {
            if (!Enabled)
            {
                step.Generate(map, parameters);
                return;
            }

            var before = Ids.Read();
            try
            {
                step.Generate(map, parameters);
            }
            finally
            {
                Write(map.Tile, step.GetType().FullName, before);
            }
        }
    }
}
