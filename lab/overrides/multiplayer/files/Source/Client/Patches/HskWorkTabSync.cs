using System;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskWorkTabSync
{
    internal static void Register()
    {
        var extensions = AccessTools.TypeByName("WorkTab.Pawn_Extensions");
        if (extensions == null) return;
        try
        {
            var manager = AccessTools.TypeByName("WorkTab.PriorityManager");
            var favourites = AccessTools.TypeByName("WorkTab.FavouriteManager");
            var commands = HskWorkTabCommands.Resolve(extensions, manager).ToArray();
            var menu = HskWorkTabCommands.LocalPresetMenu(favourites);
            Multiplayer.harmony.Patch(menu, prefix: new HarmonyMethod(
                AccessTools.DeclaredMethod(typeof(HskWorkTabSync), nameof(AllowLocalPresetMenu))));
            foreach (var method in commands)
                if (!Sync.methodBaseToInternalId.ContainsKey(method))
                    Sync.RegisterSyncMethod(method);
        }
        catch (Exception exception)
        {
            Multiplayer.loadingErrors = true;
            Log.Error($"HSK Lab could not register Work Tab commands: {exception}");
        }
    }

    private static bool AllowLocalPresetMenu()
    {
        if (Multiplayer.session == null) return true;
        Messages.Message("Work Tab's local presets are unavailable in multiplayer.", MessageTypeDefOf.RejectInput, false);
        return false;
    }
}
