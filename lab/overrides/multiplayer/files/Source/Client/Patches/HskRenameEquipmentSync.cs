using System;
using System.Collections.Generic;
using HarmonyLib;
using Multiplayer.API;

namespace Multiplayer.Client.Patches;

[HarmonyPatch(typeof(Sync), nameof(Sync.PostInitHandlers))]
internal static class HskRenameEquipmentSync
{
    private static void Prefix()
    {
        var comp = AccessTools.TypeByName("RenameEverything.CompRenamable");
        if (comp == null) return;
        var dialog = comp.Assembly.GetType("RenameEverything.Dialog_RenameThings");
        if (dialog != null && !Registered(dialog))
            Sync.RegisterSyncWorker(AccessTools.DeclaredMethod(typeof(HskRenameEquipmentSync), nameof(Dialog))
                .MakeGenericMethod(dialog, comp));
        foreach (string name in new[] { "Command_RecolourLabel", "Command_RecolourLabelFloatMenu", "Command_RemoveNameFloatMenu" })
        {
            var type = comp.Assembly.GetType("RenameEverything." + name);
            if (type != null && !Registered(type))
                Sync.RegisterSyncWorker(AccessTools.DeclaredMethod(typeof(HskRenameEquipmentSync), nameof(Command))
                    .MakeGenericMethod(type), shouldConstruct: true);
        }
    }

    private static bool Registered(Type type) =>
        SyncDict.syncWorkers.TryGetValue(type, out var entry) && entry.type == type && entry.SyncWorkerCount > 0;

    // The callbacks take their operands as parameters. Their command instances contain only local UI state.
    private static void Command<T>(SyncWorker sync, ref T value) where T : class { }

    private static void Dialog<T, TComp>(SyncWorker sync, ref T value) where T : class
    {
        if (sync.isWriting)
            sync.Write((List<TComp>)AccessTools.Field(typeof(T), "renamableComps").GetValue(value));
        else
            value = (T)Activator.CreateInstance(typeof(T), sync.Read<List<TComp>>());
    }
}
