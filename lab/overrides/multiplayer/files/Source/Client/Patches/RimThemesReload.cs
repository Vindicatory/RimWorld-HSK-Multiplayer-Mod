using System;
using System.Reflection;
using HarmonyLib;
using Multiplayer.Client.Saving;
using UnityEngine;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class RimThemesReload
{
    private static readonly Type Loader = AccessTools.TypeByName("RimThemesLite.LoaderGM");
    private static readonly Type Listener = AccessTools.TypeByName("RimThemesLite.Notify_LoadedSceneChanged_Patch");
    static MethodBase TargetMethod() => Listener == null ? null : AccessTools.DeclaredMethod(Listener, "Listener");
    static bool Prepare() => Loader != null && typeof(Component).IsAssignableFrom(Loader) && TargetMethod() != null;

    static bool Prefix()
    {
        if (!Multiplayer.reloading) return true;
        var camera = GameObject.Find("Camera");
        return ReloadInspector.NeedsThemeLoader(true, camera != null, camera != null && camera.GetComponent(Loader) != null);
    }
}
