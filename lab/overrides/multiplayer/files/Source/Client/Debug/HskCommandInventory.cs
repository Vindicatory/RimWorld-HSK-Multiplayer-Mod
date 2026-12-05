using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using LudeonTK;
using Multiplayer.Client.Patches;
using Multiplayer.Common;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static class HskCommandInventory
{
    private const string FileName = "HSK-CommandInventory.log";
    private static bool enabled = GenCommandLine.TryGetCommandLineArg("hsk-lab-autohost", out _) ||
        GenCommandLine.TryGetCommandLineArg("hsk-lab-autojoin", out _);
    private static string currentFingerprint;
    private static readonly HashSet<string> observations = new(StringComparer.Ordinal);
    private static readonly Dictionary<Assembly, string> packages = new();
    private static string CapturePath => Path.Combine(GenFilePaths.SaveDataFolderPath, FileName);

    internal static void WriteCoverage(string file, Dictionary<int, string> asserted)
    {
        try
        {
            using var writer = File.CreateText(Path.Combine(GenFilePaths.SaveDataFolderPath, file));
            writer.WriteLine("Fingerprint\tID\tRegistration\tPassing scenario on this peer");
            foreach (var handler in Sync.handlers.Where(h => !h.debugOnly && !h.hostOnly))
            {
                string registration = handler.DescribeRegistration().Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
                writer.WriteLine($"{currentFingerprint}\t{handler.syncId}\t{registration}\t{(asserted.TryGetValue(handler.syncId, out var scenario) ? scenario : "Unverified")}");
            }
        }
        catch (IOException error) { Log.Warning($"HSK command coverage export failed: {error.Message}"); }
    }

    [DebugAction("HSK Multiplayer Lab", "Start command inventory capture", allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void StartCapture()
    {
        if (!Multiplayer.ExecutingCmds || Multiplayer.GameComp?.debugMode != true)
            return;
        enabled = true;
        HskSyncRegistry.Capture();
    }

    internal static void Export(string fingerprint)
    {
        if (!enabled || currentFingerprint == fingerprint)
            return;

        string capture = Guid.NewGuid().ToString("N");
        if (!TryWrite(append: false, writer =>
        {
            Write(writer, "FILE", capture);
            Write(writer, "BEGIN", fingerprint);
            foreach (var handler in Sync.handlers)
            {
                var method = (handler as SyncMethod)?.method;
                var field = handler as SyncField;
                var type = method?.DeclaringType ?? field?.targetType;
                var module = method?.Module ?? type?.Module ?? handler.GetType().Module;
                string description = method != null ? SyncRegistryFingerprint.DescribeMethod(method) :
                    field != null ? field.memberPath : handler.DescribeRegistration().Substring(Number(handler.syncId).Length + 1);
                Write(writer, "REG", Number(handler.syncId), Package(module.Assembly), module.Assembly.GetName().Name,
                    ModuleId(module), Token(method), handler.GetType().Name,
                    description, handler.debugOnly ? "debug" : handler.hostOnly ? "host" : "player");
            }
            Write(writer, "END", fingerprint, Number(Sync.handlers.Count));
        }))
            return;

        Log.Message("HSK_COMMAND_FILE " + capture);
        currentFingerprint = fingerprint;
        observations.Clear();
    }

    private static void Observe(string kind, Module module, MethodBase method, string signature, int syncId = -1)
    {
        if (currentFingerprint == null)
            return;

        var row = new[] { "OBS", currentFingerprint, kind, Number(syncId), Package(module.Assembly),
            module.Assembly.GetName().Name, ModuleId(module), Token(method), signature };
        if (observations.Add(string.Join("\t", row)))
            TryWrite(append: true, writer => Write(writer, row));
    }

    private static void ObserveCallback(string kind, Action action)
    {
        if (currentFingerprint == null || !Multiplayer.InInterface || action == null)
            return;
        foreach (var callback in action.GetInvocationList())
        {
            var method = callback.Method;
            Observe(kind, method.Module, method, SyncRegistryFingerprint.DescribeMethod(method));
        }
    }

    private static string Package(Assembly assembly)
    {
        if (packages.TryGetValue(assembly, out var package))
            return package;
        var ids = LoadedModManager.RunningModsListForReading
            .Where(mod => mod.assemblies.loadedAssemblies.Contains(assembly))
            .Select(mod => mod.PackageIdPlayerFacing.ToLowerInvariant()).Distinct().Take(2).ToArray();
        package = ids.Length == 1 ? ids[0] :
            assembly == typeof(Thing).Assembly ? "ludeon.rimworld" :
            assembly == typeof(HskCommandInventory).Assembly ? "rwmt.multiplayer" : "-";
        packages.Add(assembly, package);
        return package;
    }

    internal static void ObserveSyncAction(MethodBase method, int syncId)
    {
        if (currentFingerprint != null && !Multiplayer.GhostMode)
            Observe("sync-action", method.Module, method, SyncRegistryFingerprint.DescribeMethod(method), syncId);
    }

    private static string Token(MethodBase method)
    {
        if (method == null || method is DynamicMethod || method.Module.Assembly.IsDynamic)
            return "-";
        try
        {
            return method.MetadataToken.ToString("X8", CultureInfo.InvariantCulture);
        }
        catch (InvalidOperationException)
        {
            return "-";
        }
    }

    private static string ModuleId(Module module) => module.Assembly.IsDynamic ? "-" : module.ModuleVersionId.ToString("D");

    private static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static bool TryWrite(bool append, Action<TextWriter> write)
    {
        try
        {
            using var writer = new StreamWriter(CapturePath, append);
            write(writer);
            return true;
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
        {
            currentFingerprint = null;
            Log.Warning($"HSK command inventory could not write {FileName}: {error.Message}");
            return false;
        }
    }

    private static void Write(TextWriter writer, params string[] values) =>
        writer.WriteLine("HSK_COMMAND\t" + string.Join("\t", values.Select(value =>
            value?.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ') ?? "-")));

    [HarmonyPatch(typeof(Command_Action), nameof(Command_Action.ProcessInput))]
    private static class GizmoAction
    {
        static void Prefix(Command_Action __instance) => ObserveCallback("gizmo", __instance.action);
    }

    [HarmonyPatch(typeof(Command_Toggle), nameof(Command_Toggle.ProcessInput))]
    private static class ToggleAction
    {
        static void Prefix(Command_Toggle __instance) => ObserveCallback("toggle", __instance.toggleAction);
    }

    [HarmonyPatch(typeof(FloatMenuOption), nameof(FloatMenuOption.Chosen))]
    private static class FloatAction
    {
        static void Prefix(FloatMenuOption __instance) => ObserveCallback("float-menu", __instance.action);
    }

    [HarmonyPatch(typeof(WindowStack), nameof(WindowStack.Add), new[] { typeof(Window) })]
    private static class ModDialog
    {
        static void Postfix(Window __0)
        {
            if (currentFingerprint == null || !Multiplayer.InInterface)
                return;
            var type = __0.GetType();
            if (type.Assembly != typeof(Window).Assembly)
                Observe("dialog-open", type.Module, null, type.FullName);
        }
    }

    [HarmonyPatch(typeof(DesignatorPatches), "WriteData")]
    private static class DesignatorAction
    {
        static void Postfix(DesignatorMode mode, Designator designator)
        {
            if (currentFingerprint == null || Multiplayer.GhostMode)
                return;
            var type = designator.GetType();
            string def = designator is Designator_Build build ? ":" + build.PlacingDef?.defName : "";
            Observe("designator", type.Module, null, type.FullName + ":" + mode + def);
        }
    }

    [HarmonyPatch(typeof(SyncUtil), nameof(SyncUtil.HandleCmd))]
    private static class CommandReplay
    {
        static void Postfix(SyncHandler __result)
        {
            if (currentFingerprint == null || __result == null)
                return;
            var method = (__result as SyncMethod)?.method;
            var module = method?.Module ?? __result.GetType().Module;
            Observe(TickPatch.currentExecutingCmdIssuedBySelf ? "local-replay" : "remote-replay",
                module, method, "-", __result.syncId);
        }
    }
}
