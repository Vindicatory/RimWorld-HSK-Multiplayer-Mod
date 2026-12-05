using System;
using System.Collections;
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
    private static PropertyInfo loadouts;
    private static PropertyInfo slots;
    private static FieldInfo loadoutId;
    private static MethodInfo loadoutById;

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

        var ce = turretType.Assembly;
        var ammoType = ce.GetType("CombatExtended.CompAmmoUser");
        var fireModesType = ce.GetType("CombatExtended.CompFireModes");
        var loadout = ce.GetType("CombatExtended.Loadout");
        var slot = ce.GetType("CombatExtended.LoadoutSlot");
        var inventory = ce.GetType("CombatExtended.ITab_Inventory");
        var manager = ce.GetType("CombatExtended.LoadoutManager");
        var callbacks = AccessTools.DeclaredMethod(ce.GetType("CombatExtended.Compatibility.Multiplayer"), "registerCallbacks",
            new[] { typeof(Func<bool>), typeof(Func<bool>), typeof(Func<bool>) });
        turretAmmo = AccessTools.Property(turretType, "CompAmmo");
        turretFireModes = AccessTools.Property(turretType, "CompFireModes");
        loadouts = manager == null ? null : AccessTools.Property(manager, "Loadouts");
        loadoutById = manager == null ? null : AccessTools.DeclaredMethod(manager, "GetLoadoutById");
        loadoutId = loadout == null ? null : AccessTools.Field(loadout, "uniqueID");
        slots = loadout == null ? null : AccessTools.Property(loadout, "OwnSlots");
        if (ammoType == null || fireModesType == null || callbacks == null || turretAmmo == null || turretFireModes == null
            || slot == null || inventory == null || loadouts == null || loadoutById == null || loadoutId == null || slots == null)
        {
            Log.Warning("HSK Lab could not resolve the Combat Extended multiplayer bridge.");
            return;
        }

        // The shipped compatibility DLL references a loader interface missing from the HSK build.
        RegisterWorker(nameof(SyncLoadout), loadout);
        RegisterWorker(nameof(SyncLoadoutSlot), slot);
        RegisterWorker(nameof(SyncInventory), inventory, shouldConstruct: true);
        RegisterWorker(nameof(SyncAmmo), ammoType);
        RegisterWorker(nameof(SyncFireModes), fireModesType);
        var genericDef = ce.GetType("CombatExtended.LoadoutGenericDef");
        if (genericDef != null)
            RegisterWorker(nameof(SyncGenericLoadoutDef), genericDef);

        HskExtendedLoadoutOwners.Register();
        callbacks.Invoke(null, new object[]
        {
            (Func<bool>)(() => Multiplayer.session != null),
            (Func<bool>)(() => Multiplayer.ExecutingCmds),
            (Func<bool>)(() => TickPatch.currentExecutingCmdIssuedBySelf),
        });

        int registered = 0;
        foreach (var type in ce.GetTypes().OrderBy(type => type.MetadataToken))
        {
            HskCeCommandRegistration.Register(type, Sync.methodBaseToInternalId.ContainsKey, (method, context, exposed) =>
            {
                var sync = Sync.RegisterSyncMethod(method);
                if (context != -1)
                    sync.SetContext((SyncContext)context);
                foreach (int index in exposed)
                    sync.ExposeParameter(index);
                registered++;
            });
        }
        Log.Message($"HSK Lab registered {registered} Combat Extended commands and five sync workers.");
    }

    private static void RegisterWorker(string name, Type type, bool shouldConstruct = false) =>
        Sync.RegisterSyncWorker(AccessTools.DeclaredMethod(typeof(HskCombatExtendedSync), name).MakeGenericMethod(type),
            shouldConstruct: shouldConstruct);

    private static void SyncLoadout<T>(SyncWorker sync, ref T value) where T : class
    {
        if (sync.isWriting) HskExtendedLoadoutOwners.Write(sync, value, GlobalId);
        else value = HskExtendedLoadoutOwners.Read(sync, ReadLoadout) as T;
    }

    private static object ReadLoadout(int id) => loadoutById.Invoke(null, new object[] { id });
    private static int GlobalId(object value)
    {
        int id = (int)loadoutId.GetValue(value);
        return ReferenceEquals(ReadLoadout(id), value) ? id : -1;
    }

    private static void SyncLoadoutSlot<T>(SyncWorker sync, ref T value) where T : class
    {
        if (sync.isWriting)
        {
            object owner = null;
            int index = -1;
            if (value != null)
                foreach (var candidate in ((IList)loadouts.GetValue(null)).Cast<object>().Concat(HskExtendedLoadoutOwners.PersonalLists()))
                {
                    index = ((IList)slots.GetValue(candidate)).IndexOf(value);
                    if (index >= 0) { owner = candidate; break; }
                }
            HskExtendedLoadoutOwners.Write(sync, owner, GlobalId);
            sync.Write(index);
        }
        else
        {
            var owner = HskExtendedLoadoutOwners.Read(sync, ReadLoadout);
            value = HskCeCommandRegistration.ReadSlot<T>(owner == null ? null : (IList)slots.GetValue(owner), sync.Read<int>());
        }
    }
    private static void SyncInventory<T>(SyncWorker sync, ref T value) where T : class { }

    // CE constructs generic slots at runtime. Their short hashes are not reliable on the wire.
    private static void SyncGenericLoadoutDef<T>(SyncWorker sync, ref T value) where T : Def, new()
    {
        if (sync.isWriting)
        {
            sync.Write(value?.defName ?? "");
            return;
        }
        string name = sync.Read<string>();
        value = name.Length == 0 ? null : DefDatabase<T>.GetNamed(name);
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
