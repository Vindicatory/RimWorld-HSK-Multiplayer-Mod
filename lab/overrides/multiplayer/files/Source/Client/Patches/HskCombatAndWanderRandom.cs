using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Verse;
using UnityRandom = UnityEngine.Random;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskCombatAndWanderRandom
{
    private static readonly MethodInfo range = AccessTools.DeclaredMethod(typeof(UnityRandom), "Range", new[] { typeof(int), typeof(int) });
    private static readonly MethodInfo value = AccessTools.PropertyGetter(typeof(UnityRandom), "value");
    private static readonly MethodInfo insideCircle = AccessTools.PropertyGetter(typeof(UnityRandom), "insideUnitCircle");
    private static readonly MethodInfo sharedRange = AccessTools.DeclaredMethod(typeof(HskCombatAndWanderRandom), nameof(JobDelay));
    private static readonly MethodInfo sharedValue = AccessTools.DeclaredMethod(typeof(HskCombatAndWanderRandom), nameof(ShellingRoll));
    private static readonly MethodInfo sharedCircle = AccessTools.DeclaredMethod(typeof(HskCombatAndWanderRandom), nameof(MortarSpread));

    static bool Prepare() => TargetMethods().Any();

    static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var (type, method) in new[]
        {
            ("CombatExtended.Verb_ShootMortarCE", "ShiftGlobalTarget"),
            ("CombatExtended.CE_Utility", "RandomGaussian"),
            ("CommonSense.JobGiver_Wander_TryGiveJob_CommonSensePatch", "Postfix"),
        })
            if (AccessTools.TypeByName(type) is { } target && AccessTools.DeclaredMethod(target, method) is { } original)
                yield return original;
    }

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(range))
                instruction.operand = sharedRange;
            else if (instruction.Calls(value))
                instruction.operand = sharedValue;
            else if (instruction.Calls(insideCircle))
                instruction.operand = sharedCircle;
            yield return instruction;
        }
    }

    private static bool SharedGame => Multiplayer.Client != null || Multiplayer.reloading;
    private static int JobDelay(int min, int max) => SharedGame ? Rand.Range(min, max) : UnityRandom.Range(min, max);
    private static float ShellingRoll() => SharedGame ? Rand.Value : UnityRandom.value;

    private static Vector2 MortarSpread()
    {
        if (!SharedGame)
            return UnityRandom.insideUnitCircle;

        // The square root yields uniform area density, matching Unity's circular sample.
        double radius = Math.Sqrt(Rand.Value);
        double angle = Rand.Value * (2 * Math.PI);
        return new Vector2((float)(radius * Math.Cos(angle)), (float)(radius * Math.Sin(angle)));
    }
}
