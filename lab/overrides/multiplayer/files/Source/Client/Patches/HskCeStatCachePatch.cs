using System.Reflection;
using HarmonyLib;
using Multiplayer.Client.Util;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskCeStatCachePatch
{
    private static readonly MethodInfo getCachedStat = FindMethod();

    static bool Prepare()
    {
        if (getCachedStat == null)
            return false;
        MpUtil.MarkNoInlining(getCachedStat);
        return true;
    }

    static MethodBase TargetMethod() => getCachedStat;

    static bool Prefix(ThingWithComps equipment, StatDef stat, ref float __result) =>
        HskCeUiCommit.ReadEquipmentStat(Multiplayer.Client != null || Multiplayer.reloading,
            () => equipment.GetStatValue(stat), ref __result);

    private static MethodInfo FindMethod()
    {
        var type = AccessTools.TypeByName("CombatExtended.StatPart_StatSelect");
        return type == null ? null : AccessTools.DeclaredMethod(type, "GetEquipmentStat",
            new[] { typeof(ThingWithComps), typeof(StatDef) });
    }
}
