using System;
using System.Linq;
using HarmonyLib;
using Multiplayer.Client.Patches;
using RimWorld;
using UnityEngine;
using Verse;

namespace Multiplayer.Client.Saving;

internal static class HskReloadUi
{
    private sealed record State(MainButtonDef MainTab, Type InspectTab, string Selection, string[] VisibleTabs,
        RimThemesReload.State Theme, bool Probe);

    private static (Game Game, State State)? pending;

    private static MainTabWindow_Inspect Inspector => (MainTabWindow_Inspect)MainButtonDefOf.Inspect.TabWindow;

    private static string Selection() => Find.Selector.SingleSelectedThing is { } thing ? $"thing-{thing.thingIDNumber}" :
        Find.Selector.SelectedZone is { } zone ? $"zone-{zone.ID}" : null;

    private static string[] VisibleTabs(MainTabWindow_Inspect pane) => pane.CurTabs?
        .Where(tab => tab.IsVisible && !tab.Hidden).Select(tab => tab.GetType().Name).ToArray() ?? Array.Empty<string>();

    [HarmonyPatch(typeof(SaveLoad), nameof(SaveLoad.SaveAndReload))]
    private static class CaptureReload
    {
        static void Prefix(out State __state)
        {
            __state = null;
            pending = null;
            if (Multiplayer.Client == null || Current.ProgramState != ProgramState.Playing) return;
            bool probe = HskFullQuicktest.ProbeHostInspector;
            Rand.PushState();
            try
            {
                var mainTab = Find.MainTabsRoot.OpenTab;
                if (probe && Find.Selector.NumSelected == 0 && (mainTab == null || mainTab == MainButtonDefOf.Inspect) &&
                    Find.CurrentMap?.mapPawns.FreeColonistsSpawned.OrderBy(pawn => pawn.thingIDNumber)
                        .FirstOrDefault(pawn => !pawn.Downed && pawn.story != null) is { } pawn)
                {
                    Find.Selector.Select(pawn, false, false);
                    InspectPaneUtility.OpenTab(typeof(ITab_Pawn_Character));
                }
                var pane = Inspector;
                bool inspectProbe = probe && Find.Selector.SingleSelectedThing is Pawn { story: not null } &&
                    Find.MainTabsRoot.OpenTab == MainButtonDefOf.Inspect;
                __state = new State(Find.MainTabsRoot.OpenTab, pane.OpenTabType, Selection(),
                    inspectProbe ? VisibleTabs(pane) : null, RimThemesReload.Capture(), inspectProbe);
                if (probe && !inspectProbe)
                    Log.Message($"{HskFullQuicktest.UiCheckMarker} SKIP no-active-colonist-inspector");
            }
            catch (Exception error)
            {
                Log.Warning($"HSK UI could not capture the interface before reload: {error}");
                if (probe) Log.Message($"{HskFullQuicktest.UiCheckMarker} FAIL interface-capture-exception");
            }
            finally { Rand.PopState(); }
        }

        static void Postfix(State __state)
        {
            if (__state == null) return;
            pending = (Current.Game, __state);
            try { RimThemesReload.Restore(__state.Theme); }
            catch (Exception error) { Log.Warning($"HSK could not check the interface theme after reload: {error}"); }
        }
    }

    [HarmonyPatch(typeof(UIRoot_Play), nameof(UIRoot_Play.UIRootOnGUI))]
    private static class RestoreAfterReload
    {
        [HarmonyPriority(Priority.Last)]
        static void Prefix()
        {
            if (pending is not { } reload || Event.current?.type != EventType.Repaint) return;
            pending = null;
            if (Current.Game != reload.Game || Multiplayer.Client == null) return;

            var state = reload.State;
            Rand.PushState();
            try
            {
                if (state.MainTab != null && Find.MainTabsRoot.OpenTab == null &&
                    (Find.CurrentMap != null || state.MainTab.validWithoutMap) &&
                    (state.MainTab != MainButtonDefOf.Inspect || state.Selection != null && state.Selection == Selection()))
                    Find.MainTabsRoot.SetCurrentTab(state.MainTab, false);

                var pane = Inspector;
                if (state.Selection != null && state.Selection == Selection() && Find.MainTabsRoot.OpenTab == MainButtonDefOf.Inspect)
                {
                    ReloadInspector.Reopen(pane.CurTabs, state.InspectTab, tab => tab.IsVisible, tab =>
                    {
                        tab.OnOpen();
                        pane.OpenTabType = tab.GetType();
                    });
                }

                if (state.Probe)
                {
                    var after = VisibleTabs(pane);
                    var themeAfter = RimThemesReload.Capture();
                    bool themeRestored = state.Theme == null || themeAfter is { SavedVanilla: true } &&
                        (!state.Theme.SavedVanilla || themeAfter == state.Theme);
                    bool passed = state.Selection == Selection() && state.InspectTab == pane.OpenTabType &&
                        state.VisibleTabs.Contains(nameof(ITab_Pawn_Character)) && state.VisibleTabs.SequenceEqual(after) && themeRestored;
                    Log.Message($"{HskFullQuicktest.UiCheckMarker} {(passed ? "PASS" : "FAIL")} selection={state.Selection}/{Selection()} " +
                        $"open={state.InspectTab?.Name}/{pane.OpenTabType?.Name} before=[{string.Join(",", state.VisibleTabs)}] " +
                        $"after=[{string.Join(",", after)}] theme-before={state.Theme} theme-after={themeAfter}");
                }
            }
            catch (Exception error)
            {
                Log.Warning($"HSK UI could not restore the interface after reload: {error}");
                if (state.Probe) Log.Message($"{HskFullQuicktest.UiCheckMarker} FAIL interface-restore-exception");
            }
            finally { Rand.PopState(); }
        }
    }
}
