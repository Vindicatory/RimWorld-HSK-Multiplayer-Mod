using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskRaidPawnCapMap
{
    private static readonly MethodInfo viewedMap = AccessTools.PropertyGetter(typeof(Find), nameof(Find.CurrentMap));
    private static readonly FieldInfo mapPawns = AccessTools.Field(typeof(Map), nameof(Map.mapPawns));
    private static readonly MethodInfo spawnedPawns = AccessTools.PropertyGetter(typeof(MapPawns), nameof(MapPawns.AllPawnsSpawned));
    private static readonly MethodInfo pawnsOnTarget = AccessTools.DeclaredMethod(typeof(HskRaidPawnCapMap), nameof(PawnsOnTarget));

    static bool Prepare() => TargetMethod() != null;
    static MethodBase TargetMethod() =>
        AccessTools.TypeByName("SK.Patch_PawnGroupKindWorker_Normal_GeneratePawns") is { } patch
            ? AccessTools.DeclaredMethod(patch, "Postfix",
                new[] { typeof(PawnGroupKindWorker_Normal), typeof(PawnGroupMakerParms), typeof(PawnGroupMaker), typeof(List<Pawn>), typeof(bool) })
            : null;

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var codes = instructions.ToList();
        for (int i = 0; i + 2 < codes.Count; i++)
        {
            if (!codes[i].Calls(viewedMap) || !codes[i + 1].LoadsField(mapPawns) || !codes[i + 2].Calls(spawnedPawns))
                continue;

            codes[i].opcode = OpCodes.Ldarg_1;
            codes[i].operand = null;
            codes[i + 1].opcode = OpCodes.Nop;
            codes[i + 1].operand = null;
            codes[i + 2].opcode = OpCodes.Call;
            codes[i + 2].operand = pawnsOnTarget;
            return codes;
        }
        throw new InvalidOperationException("Core_SK's raid cap no longer reads the expected pawn list.");
    }

    private static IReadOnlyList<Pawn> PawnsOnTarget(PawnGroupMakerParms parms)
    {
        if (Multiplayer.Client == null && !Multiplayer.reloading)
            return Find.CurrentMap.mapPawns.AllPawnsSpawned;

        var target = parms.tile >= 0 && Find.Maps is { } maps
            ? Enumerable.FirstOrDefault(maps, map => map.Tile == parms.tile)
            : null;
        // World encounters still use the ordinary group cap when no loaded map matches the destination tile.
        return target?.mapPawns.AllPawnsSpawned ?? Array.Empty<Pawn>();
    }
}
