using System;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskCeFireArc
{
    private static readonly Type arcType = AccessTools.TypeByName("CombatExtended.CompFireArc");
    private static readonly FieldInfo angle = arcType?.GetField("CurrentCenterAngle");
    private static readonly FieldInfo span = arcType?.GetField("CurrentSpan");
    private static readonly FieldInfo enabled = arcType == null ? null : AccessTools.DeclaredField(arcType, "turnedOn");
    private static readonly FieldInfo editing = arcType == null ? null : AccessTools.DeclaredField(arcType, "Editing");
    private static readonly MethodInfo adjust = arcType == null ? null :
        AccessTools.DeclaredMethod(arcType.Assembly.GetType("CombatExtended.Building_TurretGunCE"), "PostAdjustFireArc");
    private static bool Ready => angle != null && span != null && enabled != null && editing != null && adjust != null;

    private readonly record struct State(float Angle, float Span, bool Enabled);

    private static State Read(ThingComp arc) =>
        new((float)angle.GetValue(arc), (float)span.GetValue(arc), (bool)enabled.GetValue(arc));

    private static void Write(ThingComp arc, State state)
    {
        angle.SetValue(arc, state.Angle);
        span.SetValue(arc, state.Span);
        enabled.SetValue(arc, state.Enabled);
    }

    private static void Finish(ThingComp arc, State? before, bool retarget, Exception error)
    {
        if (before is not { } original)
            return;
        if (error != null)
        {
            Write(arc, original);
            return;
        }
        HskCeUiCommit.Commit(original, Read(arc), (left, right) => left.Equals(right), state => Write(arc, state),
            state => SetConfiguration(arc, state.Angle, state.Span, state.Enabled, retarget));
    }

    [SyncMethod]
    private static void SetConfiguration(ThingComp arc, float center, float width, bool active, bool retarget)
    {
        if (!Ready || !arcType.IsInstanceOfType(arc) || arc.parent?.Spawned != true)
            return;
        Write(arc, new State(center, width, active));
        if (retarget && adjust.DeclaringType.IsInstanceOfType(arc.parent))
            adjust.Invoke(arc.parent, null);
    }

    [HarmonyPatch]
    private static class ApplyEdit
    {
        private static MethodBase TargetMethod() => AccessTools.DeclaredMethod(arcType, "PostDrawExtraSelectionOverlays");
        private static bool Prepare() => Ready && TargetMethod() != null;
        private static void Prefix(ThingComp __instance, out State? __state) =>
            __state = Multiplayer.ShouldSync && (bool)editing.GetValue(__instance) ? Read(__instance) : null;
        private static void Finalizer(ThingComp __instance, State? __state, Exception __exception) =>
            Finish(__instance, __state, retarget: true, __exception);
    }

    [HarmonyPatch]
    private static class AdjustTarget
    {
        private static bool Prepare() => Ready;
        private static MethodBase TargetMethod() => adjust;
        private static bool Prefix() => !Multiplayer.ShouldSync;
    }

    [HarmonyPatch]
    private static class Toggle
    {
        private static MethodBase TargetMethod() => AccessTools.DeclaredMethod(arcType, "<CompGetGizmosExtra>b__50_0");
        private static bool Prepare() => Ready && TargetMethod() != null;
        private static void Prefix(ThingComp __instance, out State? __state) =>
            __state = Multiplayer.ShouldSync ? Read(__instance) : null;
        private static void Finalizer(ThingComp __instance, State? __state, Exception __exception) =>
            Finish(__instance, __state, retarget: false, __exception);
    }

    [HarmonyPatch]
    private static class Paste
    {
        private static MethodBase TargetMethod() =>
            AccessTools.DeclaredMethod(arcType.Assembly.GetType("CombatExtended.FireArcCopyPaster"), "PasteTo");
        private static bool Prepare() => Ready && TargetMethod() != null;
        private static void Prefix(ThingComp __0, out State? __state) =>
            __state = Multiplayer.ShouldSync ? Read(__0) : null;
        private static void Finalizer(ThingComp __0, State? __state, Exception __exception) =>
            Finish(__0, __state, retarget: false, __exception);
    }
}
