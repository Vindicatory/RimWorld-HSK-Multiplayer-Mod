using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.API;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskCeCiws
{
    private static readonly Type turretType = AccessTools.TypeByName("CombatExtended.Building_CIWS_CE");
    private static readonly Type dialogType = turretType?.Assembly.GetType("CombatExtended.CombatExtended.Dialog_ManageCIWSTargets");
    private static readonly FieldInfo ignored = turretType == null ? null : AccessTools.DeclaredField(turretType, "ignoredDefs");
    private static readonly MethodInfo refresh = dialogType == null ? null : AccessTools.DeclaredMethod(dialogType, "ResetFilterCollection");
    private static readonly ConditionalWeakTable<object, DialogState> dialogs = new();
    private static Thing openingTurret;

    private sealed record DialogState(Thing Turret)
    {
        internal List<ThingDef> LastSeen;
    }

    [SyncMethod]
    private static void SetIgnoredTargets(Thing turret, List<ThingDef> targets)
    {
        if (turret?.Spawned == true && turretType?.IsInstanceOfType(turret) == true && targets != null
            && ignored?.GetValue(turret) is List<ThingDef> current)
        {
            current.Clear();
            current.AddRange(targets);
        }
    }

    [HarmonyPatch]
    private static class Open
    {
        private static MethodBase TargetMethod() => AccessTools.DeclaredMethod(turretType, "<GetGizmos>b__7_0");
        private static bool Prepare() => ignored != null && refresh != null && TargetMethod() != null;
        private static void Prefix(Thing __instance, out Thing __state)
        {
            __state = openingTurret;
            openingTurret = Multiplayer.ShouldSync ? __instance : null;
        }
        private static void Finalizer(Thing __state) => openingTurret = __state;
    }

    [HarmonyPatch]
    private static class AssociateDialog
    {
        private static MethodBase TargetMethod() =>
            AccessTools.Constructor(dialogType, new[] { typeof(IList<ThingDef>), typeof(IList<ThingDef>) });
        private static bool Prepare() => dialogType != null && TargetMethod() != null;
        private static void Postfix(object __instance)
        {
            if (openingTurret != null)
                dialogs.Add(__instance, new DialogState(openingTurret));
        }
    }

    [HarmonyPatch]
    private static class Edit
    {
        private static MethodBase TargetMethod() => AccessTools.DeclaredMethod(dialogType, "DoWindowContents");
        private static bool Prepare() => ignored != null && refresh != null && TargetMethod() != null;

        private static void Prefix(object __instance, out List<ThingDef> __state)
        {
            __state = null;
            if (!Multiplayer.ShouldSync || !dialogs.TryGetValue(__instance, out var dialog)
                || ignored.GetValue(dialog.Turret) is not List<ThingDef> targets)
                return;
            __state = targets.ToList();
            if (dialog.LastSeen?.SequenceEqual(targets) != true)
                refresh.Invoke(__instance, null);
            dialog.LastSeen = __state;
        }

        private static void Finalizer(object __instance, List<ThingDef> __state, Exception __exception)
        {
            if (__state == null || !dialogs.TryGetValue(__instance, out var dialog)
                || ignored.GetValue(dialog.Turret) is not List<ThingDef> targets)
                return;
            if (__exception != null)
            {
                Restore(__state);
                return;
            }
            HskCeUiCommit.Commit(__state, targets.ToList(), (left, right) => left.SequenceEqual(right),
                Restore, next => SetIgnoredTargets(dialog.Turret, next));

            void Restore(List<ThingDef> original)
            {
                targets.Clear();
                targets.AddRange(original);
                refresh.Invoke(__instance, null);
            }
        }
    }
}
