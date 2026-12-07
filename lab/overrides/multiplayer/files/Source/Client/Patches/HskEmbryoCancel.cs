using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch(typeof(HumanEmbryo), "<GetGizmos>b__11_2")]
internal static class HskEmbryoCancel
{
    private static void Postfix(HumanEmbryo __instance)
    {
        if (!Multiplayer.ExecutingCmds || __instance.MapHeld is not { } map)
            return;

        // The native cancel clears implantTarget even when it leaves the operation queued.
        foreach (var patient in map.mapPawns.AllPawns.OrderBy(pawn => pawn.thingIDNumber))
        {
            if (patient.BillStack is not { } stack)
                continue;
            HskEmbryoOrderCleanup.Cancel<Bill_Medical, Thing>(__instance, stack.Bills.OfType<Bill_Medical>(),
                bill => bill.recipe == RecipeDefOf.ImplantEmbryo ? bill.uniqueRequiredIngredients : null,
                stack.Delete);
        }
    }
}
