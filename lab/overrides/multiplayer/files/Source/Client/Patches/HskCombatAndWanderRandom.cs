using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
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

[HarmonyPatch]
internal static class HskSnapOutWanderCheckpoint
{
    private static readonly MethodInfo originalWander = AccessTools.DeclaredMethod(typeof(RCellFinder), nameof(RCellFinder.RandomWanderDestFor));
    private static readonly MethodInfo checkpointWander = AccessTools.DeclaredMethod(typeof(HskSnapOutWanderCheckpoint), nameof(WanderDestination));

    static bool Prepare() => TargetMethod() != null;

    static MethodBase TargetMethod() => AccessTools.TypeByName("SnapOut.JobDriver_SnappingOut") is { } driver &&
        AccessTools.DeclaredMethod(driver, "MakeNewToils") is { } toils ? AccessTools.EnumeratorMoveNext(toils) : null;

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(originalWander))
                instruction.operand = checkpointWander;
            yield return instruction;
        }
    }

    private static IntVec3 WanderDestination(Pawn pawn, IntVec3 root, float radius,
        Func<Pawn, IntVec3, IntVec3, bool> validator, Danger danger, bool canBashDoors)
    {
        // Checkpoint loading rebuilds toils before map regions are ready. Preserve their indices.
        if ((Multiplayer.Client != null || Multiplayer.reloading) &&
            (Scribe.mode == LoadSaveMode.PostLoadInit || pawn.Map == null))
            return root;
        return RCellFinder.RandomWanderDestFor(pawn, root, radius, validator, danger, canBashDoors);
    }
}
