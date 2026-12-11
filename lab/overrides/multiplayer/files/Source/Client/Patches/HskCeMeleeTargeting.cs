using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskCeMeleeTargeting
{
    private static readonly Type VerbType = AccessTools.TypeByName("CombatExtended.Verb_MeleeAttackCE");
    private static readonly Type GizmoType = AccessTools.TypeByName("CombatExtended.CompMeleeTargettingGizmo");
    private static readonly PropertyInfo Gizmo = VerbType == null ? null : AccessTools.Property(VerbType, "CompMeleeTargettingGizmo");
    private static readonly FieldInfo Height = GizmoType == null ? null : AccessTools.DeclaredField(GizmoType, "heightInt");
    private static readonly FieldInfo BodyPart = GizmoType == null ? null : AccessTools.DeclaredField(GizmoType, "targetBodyPart");
    private static readonly MethodInfo DamageMethod = VerbType == null ? null : AccessTools.DeclaredMethod(VerbType, "ApplyMeleeDamageToTarget");
    private static readonly MethodInfo HeightMethod = GizmoType == null ? null : AccessTools.DeclaredMethod(GizmoType, "finalHeight");

    [ThreadStatic] private static object attackingGizmo;
    private static bool Ready => Gizmo != null && Height != null && BodyPart != null && DamageMethod != null && HeightMethod != null;
    private static bool Shared => Multiplayer.Client != null || Multiplayer.reloading;

    [HarmonyPatch]
    internal static class Damage
    {
        static bool Prepare() => Ready;
        static MethodBase TargetMethod() => DamageMethod;

        static void Prefix(Verb __instance, out (object Gizmo, object Part, object Previous) __state)
        {
            __state = default;
            if (!Shared || Gizmo.GetValue(__instance) is not { } gizmo)
                return;

            __state = (gizmo, BodyPart.GetValue(gizmo), attackingGizmo);
            attackingGizmo = gizmo;
            var faction = (__instance.Caster as Pawn)?.Faction;
            if (Convert.ToInt32(Height.GetValue(gizmo)) == 0 || faction == null || faction != Faction.OfPlayer)
                BodyPart.SetValue(gizmo, null);
        }

        static void Finalizer((object Gizmo, object Part, object Previous) __state)
        {
            if (__state.Gizmo == null)
                return;

            BodyPart.SetValue(__state.Gizmo, __state.Part);
            attackingGizmo = __state.Previous;
        }
    }

    [HarmonyPatch]
    internal static class HeightQuery
    {
        static bool Prepare() => Ready;
        static MethodBase TargetMethod() => HeightMethod;

        static void Prefix(object __instance, out (bool Restore, object Part) __state)
        {
            bool restore = Shared && __instance != attackingGizmo;
            __state = (restore, restore ? BodyPart.GetValue(__instance) : null);
        }

        static void Finalizer(object __instance, (bool Restore, object Part) __state)
        {
            // Automatic targeting writes the field also used for the player's saved body-part preference.
            if (__state.Restore)
                BodyPart.SetValue(__instance, __state.Part);
        }
    }
}
