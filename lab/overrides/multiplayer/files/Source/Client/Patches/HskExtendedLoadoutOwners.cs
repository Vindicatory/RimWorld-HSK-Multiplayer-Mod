using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskExtendedLoadoutOwners
{


    private static readonly Type Manager = AccessTools.TypeByName("CombatExtended.ExtendedLoadout.LoadoutMulti_Manager");
    private static readonly Type Multi = Manager?.Assembly.GetType("CombatExtended.ExtendedLoadout.Loadout_Multi");
    private static readonly FieldInfo Assignments = Manager?.GetField("assignedLoadoutsMulti", BindingFlags.NonPublic | BindingFlags.Static);
    private static readonly PropertyInfo PersonalLoadout = Multi?.GetProperty("PersonalLoadout");
    private static readonly MethodInfo Get = Manager?.GetMethod("GetLoadout", new[] { typeof(Pawn), typeof(bool) });
    private static readonly MethodInfo Notify = Multi?.GetMethod("NotifyLoadoutChanged");
    private static IDictionary Assigned => Assignments?.GetValue(null) as IDictionary;

    private static object PersonalOf(object multi) => PersonalLoadout.GetValue(multi);

    internal static void Write(SyncWorker sync, object value, Func<object, int> globalId)
    {
        int id = value == null ? -1 : globalId(value);
        if (id >= 0) { sync.Write(id); return; }
        var key = HskLoadoutOwnerKey.Identify(value, Assigned, PersonalOf);
        sync.Write(key.Kind);
        if (key.Owner != null) sync.Write(key.Owner);
    }

    internal static object Read(SyncWorker sync, Func<int, object> global)
    {
        int kind = sync.Read<int>();
        if (kind >= 0) return global(kind);
        if (kind != HskLoadoutOwnerKey.Personal && kind != HskLoadoutOwnerKey.Composite) return null;
        var pawn = sync.Read<Pawn>();
        return HskLoadoutOwnerKey.Part(kind, pawn == null ? null : Get?.Invoke(null, new object[] { pawn, false }), PersonalOf);
    }

    internal static IEnumerable<object> PersonalLists()
    {
        if (Assigned is not { } assigned) yield break;
        foreach (var multi in assigned.Values)
            if (PersonalOf(multi) is { } personal) yield return personal;
    }

    internal static void Register()
    {
        var setter = Manager?.GetMethod("SetLoadout");
        if (setter != null && !Sync.methodBaseToInternalId.ContainsKey(setter))
            Sync.RegisterSyncMethod(setter);
    }

    [HarmonyPatch]
    internal static class RefreshSlots
    {
        static bool Prepare() => Notify != null;
        static IEnumerable<MethodBase> TargetMethods()
        {
            var dialog = AccessTools.TypeByName("CombatExtended.Dialog_ManageLoadouts");
            foreach (var name in new[] { "AddLoadoutSlotGeneric", "AddLoadoutSlotSpecific", "RemoveSlot", "MoveSlot" })
                if (AccessTools.DeclaredMethod(dialog, name) is { } method) yield return method;
        }
        static void Postfix()
        {
            if (Multiplayer.ExecutingCmds && Assigned is { } assigned)
                foreach (var multi in assigned.Values) Notify.Invoke(multi, null);
        }
    }
}
