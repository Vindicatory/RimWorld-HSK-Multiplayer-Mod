using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskRecruitDisguiseMap
{
    private static readonly MethodInfo viewedMap = AccessTools.PropertyGetter(typeof(Find), nameof(Find.CurrentMap));
    private static readonly MethodInfo disguiseMap = AccessTools.DeclaredMethod(typeof(HskRecruitDisguiseMap), nameof(DisguiseMap));

    static bool Prepare() => TargetMethod() != null;
    static MethodBase TargetMethod() =>
        AccessTools.TypeByName("SK.Events.IncidentWorker_WandererJoinTraitor") is { } worker
            ? AccessTools.DeclaredMethod(worker, "SetDisguisedName", new[] { typeof(Pawn) })
            : null;

    static bool Prefix(Pawn pawn) => !UsePawnMap || pawn.Map != null;

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(viewedMap))
            {
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                instruction.operand = disguiseMap;
            }
            yield return instruction;
        }
    }

    private static bool UsePawnMap => Multiplayer.Client != null || Multiplayer.reloading;

    private static Map DisguiseMap(Pawn pawn) => UsePawnMap ? pawn.Map : Find.CurrentMap;
}
