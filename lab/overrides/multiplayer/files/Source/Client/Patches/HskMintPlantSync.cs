using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskMintPlantSync
{
    internal static MethodInfo Command { get; private set; }

    internal static void Register()
    {
        var dialog = AccessTools.TypeByName("DubsMintMenus.Dialog_FancyDanPlantSetterBob");
        Command = dialog == null ? null : AccessTools.DeclaredMethod(dialog, "SetPlant", new[] { typeof(IPlantToGrowSettable), typeof(ThingDef) });
        if (Command != null && !Sync.methodBaseToInternalId.ContainsKey(Command))
            Sync.RegisterSyncMethod(Command).CancelIfAnyArgNull();
        if (AccessTools.TypeByName("SK.Building_SunLamp") is { } lamp &&
            AccessTools.DeclaredMethod(lamp, "MakeMatchingGrowZone", Type.EmptyTypes) is { } grow &&
            !Sync.methodBaseToInternalId.ContainsKey(grow))
            Sync.RegisterSyncMethod(grow);
    }

    internal static void OpenVanillaMenu(Action open)
    {
        var mod = AccessTools.TypeByName("DubsMintMenus.DubsMintMenusMod");
        var settings = mod == null ? null : AccessTools.Field(mod, "Settings")?.GetValue(null)
            ?? AccessTools.Property(mod, "Settings")?.GetValue(null);
        var replace = settings == null ? null : AccessTools.Field(settings.GetType(), "ReplacePlantMenu");
        if (replace?.GetValue(settings) is not true)
        {
            open();
            return;
        }

        replace.SetValue(settings, false);
        try { open(); }
        finally { replace.SetValue(settings, true); }
    }
}
