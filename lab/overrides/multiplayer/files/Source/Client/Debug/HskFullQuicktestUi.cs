using System;
using System.IO;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskFullQuicktest
{
    private static string StopFile => Path.Combine(GenFilePaths.SaveDataFolderPath, "..", $"Quicktest-Stop-{token}.txt");
    private static string DoneFile => Path.Combine(GenFilePaths.SaveDataFolderPath, "..", $"Quicktest-Done-{token}.txt");
    private static float nextResultsCheck;

    private static void UpdateClosePrompt()
    {
        if (Time.realtimeSinceStartup < nextResultsCheck)
            return;
        nextResultsCheck = Time.realtimeSinceStartup + 1;
        if (File.Exists(StopFile))
        {
            Application.Quit();
            return;
        }
        if (closePromptShown || !File.Exists(DoneFile))
            return;
        string result;
        try { result = File.ReadAllText(DoneFile).Trim(); }
        catch (IOException) { return; }
        if (result is not ("PASS" or "FAIL" or "INCOMPLETE"))
            return;
        if (!finished)
            Finish("completed", result);
        if (Multiplayer.LocalServer == null || Current.ProgramState != ProgramState.Playing)
            return;
        closePromptShown = true;
        Find.WindowStack.Add(new Dialog_MessageBox(
            $"HSK Quicktest finished: {result}. Close both test instances?",
            "Close test instances", RequestClose, "Keep open"));
    }

    private static void RequestClose()
    {
        try { File.WriteAllText(StopFile, token); }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
        {
            Log.Error($"Could not request Quicktest shutdown: {error.Message}");
        }
    }

    [HarmonyPatch(typeof(UIRoot_Play), nameof(UIRoot_Play.UIRootOnGUI))]
    private static class ProgressOverlay
    {
        static void Postfix()
        {
            if (!Active || Event.current.type != EventType.Repaint) return;
            float width = Mathf.Min(390f, UI.screenWidth - 32f);
            var panel = new Rect((UI.screenWidth - width) / 2f, 70f, width, 57f);
            Widgets.DrawMenuSection(panel);
            var oldFont = Text.Font;
            var oldAnchor = Text.Anchor;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            string current = recovering ? status : !TwoPlayersReady && phase >= 0
                ? "Waiting for reconnect" : HskCommandScenarios.ActiveCaseName ?? status;
            string phaseLabel = phase < 0 ? "Starting" : phase == 0 ? "Initial" : "After reconnect";
            string reused = reusedPasses.Count == 0 ? "" : $" ({reusedPasses.Count} reused)";
            Widgets.Label(new Rect(panel.x + 8, panel.y + 4, width - 16, 22),
                $"HSK Quicktest · {phaseLabel} · {reported.Count}/{total - reusedPasses.Count}{reused}");
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(panel.x + 8, panel.y + 24, width - 16, 20), current);
            Widgets.FillableBar(new Rect(panel.x + 8, panel.y + 45, width - 16, 6),
                total == 0 ? 0f : Mathf.Clamp01((float)(reported.Count + reusedPasses.Count) / total));
            Text.Font = oldFont;
            Text.Anchor = oldAnchor;
        }
    }
}
