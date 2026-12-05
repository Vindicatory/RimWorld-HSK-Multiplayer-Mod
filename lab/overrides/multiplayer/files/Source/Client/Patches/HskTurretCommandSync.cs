using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskTurretCommandSync
{
    internal static MethodInfo ResolveControl(Type type, string name, Type[] parameters)
    {
        // A method reflected through a derived type is a different key in the sync registry.
        while (type != null)
        {
            if (AccessTools.DeclaredMethod(type, name, parameters) is { } method)
                return method;
            type = type.BaseType;
        }
        return null;
    }

    internal static void Register()
    {
        var turret = AccessTools.TypeByName("CombatExtended.Building_TurretGunCE");
        if (turret == null)
            return;

        // This CE build uses its own SyncMethod attribute, which Multiplayer's attribute scanner does not consume.
        Register("OrderAttack", new[] { typeof(LocalTargetInfo) });
        Register("SyncedResetForcedTarget", Type.EmptyTypes);
        Register("ToggleHoldFire", Type.EmptyTypes);

        void Register(string name, Type[] parameters)
        {
            var method = AccessTools.DeclaredMethod(turret, name, parameters);
            if (method != null && !Sync.methodBaseToInternalId.ContainsKey(method))
                Sync.RegisterSyncMethod(method);
        }
    }
}
