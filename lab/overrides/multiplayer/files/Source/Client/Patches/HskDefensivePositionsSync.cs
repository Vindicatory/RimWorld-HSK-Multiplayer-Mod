using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskDefensivePositionsSync
{
    private static readonly (string Type, string Name)[] controls =
    {
        ("DefensivePositionsManager", "ToggleAdvancedMode"),
        ("DefensivePositionsManager", "set_LastAdvancedControlUsed"),
        ("PawnSavedPositionHandler", "SetDefensivePosition"),
        ("PawnSavedPositionHandler", "DiscardSavedPosition"),
        ("PawnSquadHandler", "ReassignSquadMembers"),
        ("PawnSquadHandler", "ClearSquad"),
    };

    private static readonly string[] workerNames = { "ManagerSyncer", "PawnHandlerSyncer", "SquadHandlerSyncer" };
    private static readonly Type legacy = AccessTools.TypeByName("DefensivePositions.Compat_MultiplayerAPI");
    private static readonly MethodInfo legacyInitialize = legacy?.GetMethod("Initialize", BindingFlags.Public | BindingFlags.Static);

    internal static void Register()
    {
        if (!LoadedModManager.RunningModsListForReading.Any(mod =>
                string.Equals(mod.PackageIdPlayerFacing, "unlimitedhugs.defensivepositions", StringComparison.OrdinalIgnoreCase)))
            return;
        try
        {
            var commands = HskModCommandResolver.FindInstanceCommands(legacy?.Assembly, "DefensivePositions.", controls);
            var workers = workerNames.Select(name => legacy == null ? null : AccessTools.DeclaredMethod(legacy, name)).ToArray();
            if (commands == null || workers.Any(worker => worker == null))
                throw new InvalidOperationException("The Defensive Positions command or worker signatures could not be resolved.");
            foreach (var worker in workers)
                Sync.RegisterSyncWorker(worker);
            foreach (var command in commands)
                if (!Sync.methodBaseToInternalId.ContainsKey(command))
                    Sync.RegisterSyncMethod(command).CancelIfAnyArgNull();
            Log.Message($"HSK Lab registered {commands.Length} Defensive Positions commands and {workers.Length} sync workers.");
        }
        catch (Exception error)
        {
            Multiplayer.loadingErrors = true;
            Log.Error($"HSK Lab could not register Defensive Positions: {error}");
        }
    }

    [HarmonyPatch]
    private static class LegacyVersionCheck
    {
        static bool Prepare() => legacyInitialize != null;
        static MethodBase TargetMethod() => legacyInitialize;

        // The lab installs the pinned mod's commands through the active Multiplayer API.
        static bool Prefix() => false;
    }
}
