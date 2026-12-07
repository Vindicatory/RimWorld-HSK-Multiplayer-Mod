using System;
using System.Linq;
using HarmonyLib;
using Multiplayer.Client.Patches;
using RimWorld;
using RimWorld.Planet;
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

    private static bool PrepareProbe()
    {
        var map = HskFullQuicktest.TestMap;
        var pawn = ReloadInspector.ProbeSubject(map?.mapPawns.AllPawnsSpawned,
            candidate => candidate.Faction?.IsPlayer == true && candidate.RaceProps.Humanlike && candidate.story != null,
            candidate => candidate.thingIDNumber);
        if (pawn == null)
        {
            HskFullQuicktest.PublishResult($"{HskFullQuicktest.UiCheckMarker} SKIP no-probe-colonist map={map?.uniqueID ?? -1}");
            return false;
        }

        if (Find.CurrentMap != map) Current.Game.CurrentMap = map;
        Find.World.renderer.wantedMode = WorldRenderMode.None;
        Find.Selector.ClearSelection();
        Find.Selector.Select(pawn, false, false);
        Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Inspect, false);
        InspectPaneUtility.OpenTab(typeof(ITab_Pawn_Character));
        bool prepared = Find.Selector.SingleSelectedThing == pawn && Inspector.OpenTabType == typeof(ITab_Pawn_Character);
        if (!prepared)
            HskFullQuicktest.PublishResult($"{HskFullQuicktest.UiCheckMarker} FAIL could-not-open-bio pawn={pawn.thingIDNumber} selection={Selection()} " +
                $"main-tab={Find.MainTabsRoot.OpenTab?.defName} tabs=[{string.Join(",", VisibleTabs(Inspector))}]");
        return prepared;
    }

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
                bool inspectProbe = probe && PrepareProbe();
                var pane = Inspector;
                __state = new State(Find.MainTabsRoot.OpenTab, pane.OpenTabType, Selection(),
                    inspectProbe ? VisibleTabs(pane) : null, RimThemesReload.Capture(), inspectProbe);
            }
            catch (Exception error)
            {
                Log.Warning($"HSK UI could not capture the interface before reload: {error}");
                if (probe) HskFullQuicktest.PublishResult($"{HskFullQuicktest.UiCheckMarker} FAIL interface-capture-exception");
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
                    HskFullQuicktest.PublishResult($"{HskFullQuicktest.UiCheckMarker} {(passed ? "PASS" : "FAIL")} selection={state.Selection}/{Selection()} " +
                        $"open={state.InspectTab?.Name}/{pane.OpenTabType?.Name} before=[{string.Join(",", state.VisibleTabs)}] " +
                        $"after=[{string.Join(",", after)}] theme-before={state.Theme} theme-after={themeAfter}");
                }
            }
            catch (Exception error)
            {
                Log.Warning($"HSK UI could not restore the interface after reload: {error}");
                if (state.Probe) HskFullQuicktest.PublishResult($"{HskFullQuicktest.UiCheckMarker} FAIL interface-restore-exception");
            }
            finally { Rand.PopState(); }
        }
    }
}
