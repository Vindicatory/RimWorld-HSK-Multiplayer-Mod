using System;
using System.Reflection;
using HarmonyLib;
using Multiplayer.Client.Saving;
using RimWorld;
using UnityEngine;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class RimThemesReload
{
    private static readonly Type themes = AccessTools.TypeByName("RimThemesLite.Themes");
    private static readonly FieldInfo themeKey = AccessTools.TypeByName("RimThemesLite.Settings") is { } settings
        ? AccessTools.Field(settings, "curTheme") : null;
    private static readonly FieldInfo initialized = themes == null ? null : AccessTools.Field(themes, "initialized");
    private static readonly FieldInfo savedVanilla = themes == null ? null : AccessTools.Field(themes, "vanillaThemeSaved");
    private static readonly FieldInfo cursorFirstSet = themes == null ? null : AccessTools.Field(themes, "cursorFirstSet");
    private static readonly MethodInfo apply = themes == null ? null : AccessTools.DeclaredMethod(themes, "changeThemeNow",
        new[] { typeof(string), typeof(bool) });
    private static string restoreKey;
    private static bool triedInitialization;

    internal sealed record State(string Key, bool SavedVanilla, Color OptionColor, string Atlas);

    internal static State Capture()
    {
        if (themeKey?.GetValue(null) is not string key) return null;
        var atlas = Widgets.ButtonBGAtlas;
        string button = "missing";
        if (atlas != null)
        {
            button = $"{atlas.name}/{atlas.width}x{atlas.height}";
            if (atlas.isReadable)
                button += $"/{atlas.GetPixel(atlas.width / 4, atlas.height / 4)}:{atlas.GetPixel(atlas.width / 2, atlas.height / 2)}";
        }
        return new State(key, savedVanilla?.GetValue(null) is true, Widgets.NormalOptionColor, button);
    }

    internal static void Restore(State before)
    {
        if (before is { SavedVanilla: true } && before != Capture())
            restoreKey = before.Key;
    }

    [HarmonyPatch(typeof(UIRoot_Play), nameof(UIRoot_Play.UIRootOnGUI))]
    private static class ApplyInPlay
    {
        static bool Prepare() => apply != null && themeKey != null && savedVanilla != null && initialized != null;

        [HarmonyPriority(Priority.First)]
        static void Prefix()
        {
            if (Multiplayer.Client == null || Multiplayer.reloading || Event.current?.type != EventType.Repaint ||
                (restoreKey == null && triedInitialization))
                return;
            bool wasApplied = savedVanilla.GetValue(null) is true;
            if (!ReloadInspector.NeedsThemeApplication(initialized.GetValue(null) is true, wasApplied, restoreKey != null))
            {
                triedInitialization = wasApplied;
                return;
            }
            string key = restoreKey ?? themeKey.GetValue(null) as string;
            restoreKey = null;
            triedInitialization = true;
            if (string.IsNullOrEmpty(key)) return;

            Rand.PushState();
            try
            {
                apply.Invoke(null, new object[] { key, false });
                if (savedVanilla.GetValue(null) is true)
                    cursorFirstSet?.SetValue(null, true);
                Log.Message($"HSK_UI_THEME {(wasApplied ? "restored" : "initialized")} {Capture()}");
            }
            catch (Exception error)
            {
                Log.Warning($"HSK could not apply the local interface theme: {error}");
            }
            finally
            {
                Rand.PopState();
            }
        }
    }

    [HarmonyPatch]
    private static class ReuseCameraLoader
    {
        private static readonly Type loader = AccessTools.TypeByName("RimThemesLite.LoaderGM");
        private static readonly Type listener = AccessTools.TypeByName("RimThemesLite.Notify_LoadedSceneChanged_Patch");
        static MethodBase TargetMethod() => listener == null ? null : AccessTools.DeclaredMethod(listener, "Listener");
        static bool Prepare() => loader != null && typeof(Component).IsAssignableFrom(loader) && TargetMethod() != null;

        static bool Prefix()
        {
            if (!Multiplayer.reloading) return true;
            var camera = GameObject.Find("Camera");
            return ReloadInspector.NeedsThemeLoader(true, camera != null, camera != null && camera.GetComponent(loader) != null);
        }
    }
}
