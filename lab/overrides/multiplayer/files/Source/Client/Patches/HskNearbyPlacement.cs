using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskNearbyPlacement
{
    private delegate bool Direct(Thing item, IntVec3 cell, Rot4 rotation, Map map, out Thing placed, Action<Thing, int> callback);
    private delegate bool FindNear(IntVec3 center, Rot4 rotation, Map map, Thing item, bool allowStacking,
        out IntVec3 cell, Predicate<IntVec3> validator);

    private static readonly MethodInfo directMethod = AccessTools.DeclaredMethod(typeof(GenPlace), "TryPlaceDirect");
    private static readonly MethodInfo findMethod = AccessTools.DeclaredMethod(typeof(GenPlace), "TryFindPlaceSpotNear");
    private static readonly MethodInfo retryMethod = AccessTools.DeclaredMethod(typeof(HskNearbyPlacement), nameof(PlaceWithFallback));
    private static readonly Direct placeDirect = (Direct)directMethod?.CreateDelegate(typeof(Direct));
    private static readonly FindNear findNear = (FindNear)findMethod?.CreateDelegate(typeof(FindNear));

    static bool Prepare() => placeDirect != null && findNear != null && TargetMethod() != null;

    static MethodBase TargetMethod() => AccessTools.DeclaredMethod(typeof(GenPlace), nameof(GenPlace.TryPlaceThing), new[]
    {
        typeof(Thing), typeof(IntVec3), typeof(Map), typeof(ThingPlaceMode), typeof(Thing).MakeByRefType(),
        typeof(Action<Thing, int>), typeof(Predicate<IntVec3>), typeof(Rot4),
    });

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        bool near = false;
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(findMethod)) near = true;
            if (near && instruction.Calls(directMethod))
            {
                // Pass the original search origin and validator to the Near branch only.
                yield return new CodeInstruction(OpCodes.Ldarg_1).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                yield return new CodeInstruction(OpCodes.Ldarg_S, (byte)6);
                instruction.operand = retryMethod;
                near = false;
            }
            yield return instruction;
        }
    }

    private static bool PlaceWithFallback(Thing item, IntVec3 cell, Rot4 rotation, Map map, out Thing placed,
        Action<Thing, int> callback, IntVec3 center, Predicate<IntVec3> validator)
    {
        if (item.def.category != ThingCategory.Item || (Multiplayer.Client == null && !Multiplayer.reloading))
            return placeDirect(item, cell, rotation, map, out placed, callback);

        int quantity = item.stackCount;
        if (placeDirect(item, cell, rotation, map, out placed, callback))
            return true;
        // The original outer loop already handles partial placement.
        if (item.Destroyed || item.Spawned || item.stackCount != quantity)
            return false;

        return Retry(item, cell, rotation, map, out placed, callback, center, validator, quantity);
    }

    private static bool Retry(Thing item, IntVec3 rejected, Rot4 rotation, Map map, out Thing placed,
        Action<Thing, int> callback, IntVec3 center, Predicate<IntVec3> validator, int quantity)
    {
        bool TryPlace(IntVec3 candidate, out Thing result) => placeDirect(item, candidate, rotation, map, out result, callback);
        bool Find(Predicate<IntVec3> allowed, out IntVec3 next) => findNear(center, rotation, map, item, true, out next, allowed);
        return HskPlacementRetry.TryOtherCells<IntVec3, Thing>(rejected, () => !item.Destroyed && !item.Spawned &&
            item.stackCount == quantity, validator, TryPlace, Find, out placed);
    }
}
