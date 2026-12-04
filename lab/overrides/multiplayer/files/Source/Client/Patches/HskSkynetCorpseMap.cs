using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskSkynetCorpseMap
{
    private static readonly System.Type corpseComp = AccessTools.TypeByName("Skynet.SkynetCorpseComp");
    private static readonly MethodInfo currentMap = AccessTools.PropertyGetter(typeof(Find), nameof(Find.CurrentMap));

    static bool Prepare() => TargetMethods().Any();

    static IEnumerable<MethodBase> TargetMethods()
    {
        if (corpseComp != null && AccessTools.DeclaredMethod(corpseComp, "CompTick") is { } tick)
            yield return tick;
        if (corpseComp != null && AccessTools.DeclaredMethod(corpseComp, "CreateAgent") is { } create &&
            create.GetParameters() is { Length: 3 } parameters && parameters[1].ParameterType == typeof(Map))
            yield return create;
    }

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        bool create = original.Name == "CreateAgent";
        var load = create ? OpCodes.Ldarg_2 : OpCodes.Ldarg_0;
        var map = AccessTools.DeclaredMethod(typeof(HskSkynetCorpseMap), create ? nameof(AgentMap) : nameof(TickMap));
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(currentMap))
            {
                var argument = new CodeInstruction(load);
                argument.MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                yield return argument;
                instruction.operand = map;
            }
            yield return instruction;
        }
    }

    private static Map TickMap(ThingComp comp) => AgentMap(comp.parent?.MapHeld);
    private static Map AgentMap(Map map) => Multiplayer.Client != null || Multiplayer.reloading ? map : Find.CurrentMap;
}
