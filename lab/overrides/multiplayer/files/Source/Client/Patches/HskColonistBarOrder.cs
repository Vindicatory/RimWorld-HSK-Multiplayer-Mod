using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch(typeof(ColonistBar), nameof(ColonistBar.Reorder))]
internal static class HskColonistBarOrder
{
    static bool Prefix(ColonistBar __instance, int from, int to, int entryGroup)
    {
        if (!Multiplayer.ShouldSync) return true;

        // Resolve the drag against the entries the sender actually saw. Group numbers
        // and cached portrait positions are local UI state.
        var order = __instance.cachedEntries
            .Where(entry => entry.group == entryGroup && entry.pawn != null)
            .Select(entry => entry.pawn).ToList();
        if (from < 0 || from >= order.Count || to < 0 || to > order.Count ||
            to == from || to == from + 1) return false;

        var moved = order[from];
        order.RemoveAt(from);
        order.Insert(to > from ? to - 1 : to, moved);
        ApplyOrder(order);
        return false;
    }

    [SyncMethod]
    internal static void ApplyOrder(List<Pawn> order)
    {
        if (order == null || order.Count < 2 || Enumerable.Any(order, p => p?.playerSettings == null || p.Destroyed) ||
            order.Distinct().Count() != order.Count) return;

        // A pawn can leave the group while the command is in flight.
        var map = order[0].MapHeld;
        if (map != null)
        {
            if (Enumerable.Any(order, p => p.MapHeld != map)) return;
        }
        else
        {
            var caravan = order[0].GetCaravan();
            if (caravan == null || Enumerable.Any(order, p => p.GetCaravan() != caravan)) return;
        }

        for (int i = 0; i < order.Count; i++)
            order[i].playerSettings.displayOrder = i + 1;
        Find.ColonistBar?.MarkColonistsDirty();
        MainTabWindowUtility.NotifyAllPawnTables_PawnsChanged();
    }
}
