using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch(typeof(GenDebug), nameof(GenDebug.ClearArea))]
internal static class HskClearAreaOrder
{
    private static readonly MethodInfo snapshot = AccessTools.DeclaredMethod(typeof(Enumerable), nameof(Enumerable.ToList),
        generics: new[] { typeof(Thing) });
    private static readonly MethodInfo orderedSnapshot = AccessTools.DeclaredMethod(typeof(HskClearAreaOrder), nameof(Snapshot));

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(snapshot))
                instruction.operand = orderedSnapshot;
            yield return instruction;
        }
    }

    private static List<Thing> Snapshot(IEnumerable<Thing> things) => Multiplayer.Client != null || Multiplayer.reloading
        ? HskDeterministicCandidates.Snapshot(things, thing => thing.thingIDNumber)
        : things.ToList();
}
