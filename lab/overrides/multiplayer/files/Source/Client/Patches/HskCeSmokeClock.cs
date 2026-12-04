using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskCeSmokeClock
{
    private const int UpdateInterval = 30;
    private static readonly Type smoke = AccessTools.TypeByName("CombatExtended.Smoke");
    private static readonly MethodInfo range = AccessTools.DeclaredMethod(typeof(Rand), "Range", new[] { typeof(int), typeof(int) });
    private static readonly MethodInfo initialOffset = AccessTools.DeclaredMethod(typeof(HskCeSmokeClock), nameof(InitialOffset));

    static bool Prepare() => TargetMethod() != null && AccessTools.DeclaredField(smoke, "updateTickOffset")?.FieldType == typeof(int);
    static MethodBase TargetMethod() => smoke == null ? null
        : AccessTools.DeclaredMethod(smoke, "SpawnSetup", new[] { typeof(Map), typeof(bool) });

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(range))
                instruction.operand = initialOffset;
            yield return instruction;
        }
    }

    static void Postfix(Thing __instance, ref int ___updateTickOffset)
    {
        // The base spawn assigns the thing ID. Use that ID for the same diffusion phase after a reload.
        if (SharedGame)
            ___updateTickOffset = (int)((uint)__instance.thingIDNumber % UpdateInterval);
    }

    private static bool SharedGame => Multiplayer.Client != null || Multiplayer.reloading;
    private static int InitialOffset(int min, int max) => SharedGame ? 0 : Rand.Range(min, max);
}
