using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch(typeof(IdeoManager), nameof(IdeoManager.Remove))]
internal static class HskFactionIdeologyRetention
{
    // World generation can request removal before hosting. A faction saves its ideologies by reference.
    private static bool Prefix(Ideo ideo, ref bool __result)
    {
        if (ideo == null) return true;
        foreach (var faction in Find.FactionManager.AllFactions)
        {
            if (faction.ideos?.Has(ideo) != true) continue;
            __result = false;
            return false;
        }
        return true;
    }
}
