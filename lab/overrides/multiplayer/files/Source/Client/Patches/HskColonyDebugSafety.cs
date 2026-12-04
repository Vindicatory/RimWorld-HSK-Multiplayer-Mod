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
internal static class HskColonyDebugSafety
{
    private static readonly Type colonyMaker = AccessTools.TypeByName("WhileYoureUp.Mod");

    static bool Prepare() => colonyMaker != null && TargetMethod() != null;
    static MethodBase TargetMethod() => AccessTools.DeclaredMethod(colonyMaker, "MakeColonyWyu", Type.EmptyTypes);

    static void Prefix(out (bool GodMode, bool AllowDestroy) __state) =>
        __state = (DebugSettings.godMode, Thing.allowDestroyNonDestroyable);

    static void Finalizer((bool GodMode, bool AllowDestroy) __state)
    {
        DebugSettings.godMode = __state.GodMode;
        Thing.allowDestroyNonDestroyable = __state.AllowDestroy;
    }

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var body = instructions.ToList();
        var settings = AccessTools.Field(typeof(Zone_Stockpile), "settings");
        var priority = AccessTools.PropertySetter(typeof(StorageSettings), nameof(StorageSettings.Priority));
        var designate = AccessTools.Method(typeof(Designator), nameof(Designator.DesignateMultiCell));
        for (int index = 0; index < body.Count; index++)
        {
            if (body[index].Calls(designate))
            {
                body[index].opcode = OpCodes.Call;
                body[index].operand = AccessTools.DeclaredMethod(typeof(HskColonyDebugSafety), nameof(DesignateAccepted));
            }
            if (index + 3 >= body.Count || body[index].opcode != OpCodes.Castclass ||
                !Equals(body[index].operand, typeof(Zone_Stockpile)) || !body[index + 1].LoadsField(settings) ||
                !body[index + 3].Calls(priority))
                continue;

            body[index].opcode = OpCodes.Nop;
            body[index].operand = null;
            body[index + 1].opcode = OpCodes.Nop;
            body[index + 1].operand = null;
            body[index + 3].opcode = OpCodes.Call;
            body[index + 3].operand = AccessTools.DeclaredMethod(typeof(HskColonyDebugSafety), nameof(SetStockpilePriority));
        }
        return body;
    }

    private static void DesignateAccepted(Designator designator, IEnumerable<IntVec3> cells)
    {
        var accepted = cells.Where(cell => designator.CanDesignateCell(cell).Accepted).ToArray();
        if (accepted.Length != 0)
            designator.DesignateMultiCell(accepted);
    }

    private static void SetStockpilePriority(Zone zone, StoragePriority priority)
    {
        if (zone is Zone_Stockpile { settings: not null } stockpile)
            stockpile.settings.Priority = priority;
    }
}
