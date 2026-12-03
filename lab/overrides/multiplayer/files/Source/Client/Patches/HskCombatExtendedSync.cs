using System;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskCombatExtendedSync
{
    private static Type turretType;
    private static PropertyInfo turretAmmo;
    private static PropertyInfo turretFireModes;

    internal static void Register()
    {
        turretType = AccessTools.TypeByName("CombatExtended.Building_TurretGunCE");
        if (turretType == null)
            return;

        try
        {
            RegisterBridge();
        }
        catch (Exception exception)
        {
            Multiplayer.loadingErrors = true;
            Log.Error($"HSK Lab could not initialize Combat Extended multiplayer sync: {exception}");
        }
        HskTurretCommandSync.Register();
        RegisterAutoloaderControls();
        var ammo = turretType.Assembly.GetType("CombatExtended.CompAmmoUser");
        RegisterControl(ammo, "<CompGetGizmosExtra>b__86_0", debugOnly: true);
        RegisterControl(ammo, "<CompGetGizmosExtra>b__86_1", debugOnly: true);
    }

    private static void RegisterBridge()
    {
        var content = LoadedModManager.RunningModsListForReading
            .FirstOrDefault(mod => mod.assemblies.loadedAssemblies.Contains(turretType.Assembly));
        if (content == null || content.assemblies.loadedAssemblies.Any(assembly => assembly.GetName().Name == "MultiplayerCompat"))
            return;

        var path = Path.Combine(content.RootDir, "AssembliesCompat", "MultiplayerCompat.dll");
        if (!File.Exists(path))
            return;

        var bridge = Assembly.LoadFrom(path).GetType("CombatExtended.Compatibility.MultiplayerAPI.MultiplayerCompat");
        var ammoType = turretType.Assembly.GetType("CombatExtended.CompAmmoUser");
        var fireModesType = turretType.Assembly.GetType("CombatExtended.CompFireModes");
        var callbacks = AccessTools.DeclaredMethod(turretType.Assembly.GetType("CombatExtended.Compatibility.Multiplayer"), "registerCallbacks",
            new[] { typeof(Func<bool>), typeof(Func<bool>), typeof(Func<bool>) });
        turretAmmo = AccessTools.Property(turretType, "CompAmmo");
        turretFireModes = AccessTools.Property(turretType, "CompFireModes");
        var workers = new[] { "SyncLoadout", "SyncLoadoutSlot", "SyncITab_Inventory" }
            .Select(name => bridge == null ? null : AccessTools.DeclaredMethod(bridge, name)).ToArray();
        if (ammoType == null || fireModesType == null || callbacks == null || turretAmmo == null || turretFireModes == null
            || workers.Any(worker => worker == null))
        {
            Log.Warning("HSK Lab could not resolve the Combat Extended multiplayer bridge.");
            return;
        }

        // Keep CE's loadout and inventory serializers. Resolve ammo components safely for weapons, turrets, and autoloaders.
        foreach (var worker in workers)
            Sync.RegisterSyncWorker(worker, shouldConstruct: worker.Name == "SyncITab_Inventory");
        var syncAmmo = AccessTools.DeclaredMethod(typeof(HskCombatExtendedSync), nameof(SyncAmmo));
        var syncFireModes = AccessTools.DeclaredMethod(typeof(HskCombatExtendedSync), nameof(SyncFireModes));
        Sync.RegisterSyncWorker(syncAmmo.MakeGenericMethod(ammoType));
        Sync.RegisterSyncWorker(syncFireModes.MakeGenericMethod(fireModesType));

        callbacks.Invoke(null, new object[]
        {
            (Func<bool>)(() => Multiplayer.session != null),
            (Func<bool>)(() => Multiplayer.ExecutingCmds),
            (Func<bool>)(() => TickPatch.currentExecutingCmdIssuedBySelf),
        });

        foreach (var type in turretType.Assembly.GetTypes().OrderBy(type => type.MetadataToken))
        {
            HskCeCommandRegistration.Register(type, Sync.methodBaseToInternalId.ContainsKey, (method, context, exposed) =>
            {
                var sync = Sync.RegisterSyncMethod(method);
                if (context != -1)
                    sync.SetContext((SyncContext)context);
                foreach (int index in exposed)
                    sync.ExposeParameter(index);
            });
        }
    }

    private static void RegisterAutoloaderControls()
    {
        var autoloader = turretType.Assembly.GetType("CombatExtended.Building_AutoloaderCE");
        if (autoloader == null)
            return;
        RegisterControl(autoloader, "DropAmmo");
        RegisterControl(autoloader, "<GetGizmos>b__32_0");
        RegisterControl(autoloader, "<GetGizmos>b__32_5");
        RegisterControl(autoloader, "<GetGizmos>b__32_1", debugOnly: true);
        RegisterControl(autoloader, "<GetGizmos>b__32_2", debugOnly: true);
        RegisterControl(autoloader, "<GetGizmos>b__32_3", debugOnly: true);
    }

    private static void RegisterControl(Type type, string name, bool debugOnly = false)
    {
        var method = HskCeCommandRegistration.FindControl(type, name, Sync.methodBaseToInternalId.ContainsKey);
        if (method == null)
            return;
        var sync = Sync.RegisterSyncMethod(method);
        if (debugOnly)
            sync.SetDebugOnly();
    }

    private static void SyncAmmo<T>(SyncWorker sync, ref T comp) where T : ThingComp =>
        SyncTurretComp(sync, ref comp, turretAmmo);

    private static void SyncFireModes<T>(SyncWorker sync, ref T comp) where T : ThingComp =>
        SyncTurretComp(sync, ref comp, turretFireModes);

    private static void SyncTurretComp<T>(SyncWorker sync, ref T comp, PropertyInfo resolve) where T : ThingComp
    {
        if (sync.isWriting)
        {
            var parent = comp?.parent;
            var caster = parent?.TryGetComp<CompEquippable>()?.PrimaryVerb?.Caster;
            var turret = HskCeUiCommit.TurretOwner<Thing>(parent, caster, turretType.IsInstanceOfType);
            sync.Write(turret != null);
            if (turret != null)
                sync.Write(turret);
            else
                sync.Write<ThingComp>(comp);
        }
        else if (sync.Read<bool>())
        {
            var turret = sync.Read<Thing>();
            comp = turretType.IsInstanceOfType(turret) ? resolve.GetValue(turret) as T : null;
        }
        else
        {
            comp = sync.Read<ThingComp>() as T;
        }
    }
}
