using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Multiplayer.Common;
using Verse;

namespace Multiplayer.Client;

internal static class HskSyncRegistry
{
    public static SyncRegistryFingerprint Capture()
    {
        bool registrationsPresent = RequiredCombatExtendedRegistrationsPresent();
        bool ready = !Multiplayer.loadingErrors && registrationsPresent;
        var fingerprint = SyncRegistryFingerprint.Create(Sync.handlers.Select(handler => handler.DescribeRegistration()),
            Multiplayer.serialization.DescribeRegisteredSerializers().Concat(DescribeIndexedTypes()), ready);
        Log.Message($"HSK Lab sync registry: commands={fingerprint.Commands}, serializers={fingerprint.Serializers}, ready={ready}, loadingErrors={Multiplayer.loadingErrors}, requiredCeBindings={registrationsPresent}");
        HskCommandInventory.Export(fingerprint.Commands);
        return fingerprint;
    }

    private static IEnumerable<string> DescribeIndexedTypes()
    {
        foreach (var (group, types) in new[]
        {
            ("def", DefSerialization.DefTypes), ("session", ApiSerialization.sessions), ("simple", ApiSerialization.syncSimples),
            ("game-comp", CompSerialization.gameCompTypes), ("world-comp", CompSerialization.worldCompTypes),
            ("map-comp", CompSerialization.mapCompTypes), ("thing-comp", CompSerialization.thingCompTypes),
            ("hediff-comp", CompSerialization.hediffCompTypes), ("ability-comp", CompSerialization.abilityCompTypes),
            ("world-object-comp", CompSerialization.worldObjectCompTypes),
        })
            yield return group + ":" + string.Join("|", types.Select(SyncRegistryFingerprint.DescribeType));

        foreach (var type in ApiSerialization.syncSimples)
            yield return "simple-fields:" + SyncRegistryFingerprint.DescribeType(type) + ":" + string.Join("|",
                AccessTools.GetDeclaredFields(type).Select(field => field.Name + ":" + SyncRegistryFingerprint.DescribeType(field.FieldType)));
    }

    private static bool RequiredCombatExtendedRegistrationsPresent()
    {
        var ce = LoadedModManager.RunningModsListForReading.FirstOrDefault(mod =>
            string.Equals(mod.PackageIdPlayerFacing, "ceteam.combatextended", StringComparison.OrdinalIgnoreCase));
        if (ce == null)
            return true;

        var assembly = ce.assemblies.loadedAssemblies.FirstOrDefault(candidate => candidate.GetName().Name == "CombatExtended");
        bool ready = assembly != null;
        foreach (var (typeName, member) in new[]
        {
            ("CompFireModes", "ToggleFireMode"), ("CompFireModes", "ToggleAimMode"), ("CompFireModes", "ChangeTargetMode"),
            ("Building_TurretGunCE", "OrderAttack"), ("Building_TurretGunCE", "ToggleHoldFire"),
            ("CompAmmoUser", "SyncedTryStartReload"), ("Command_Reload", "SetAmmoType"),
        })
        {
            var type = assembly?.GetType("CombatExtended." + typeName);
            if (type != null && AccessTools.GetDeclaredMethods(type).Any(method => method.Name == member &&
                    Sync.methodBaseToInternalId.ContainsKey(method)))
                continue;
            Log.Error($"HSK Lab required CE command is missing: {typeName}.{member}");
            ready = false;
        }

        foreach (var name in new[] { "CompAmmoUser", "CompFireModes", "Loadout", "LoadoutSlot", "ITab_Inventory" })
        {
            var type = assembly?.GetType("CombatExtended." + name);
            if (type != null && SyncDict.syncWorkers.TryGetValue(type, out var entry) && entry.type == type && entry.SyncWorkerCount > 0)
                continue;
            Log.Error($"HSK Lab required CE serializer is missing: {name}");
            ready = false;
        }
        return ready;
    }
}
