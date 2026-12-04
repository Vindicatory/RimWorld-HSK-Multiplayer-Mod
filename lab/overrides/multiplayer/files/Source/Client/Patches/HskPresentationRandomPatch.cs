using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Multiplayer.Client.Desyncs;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskPresentationRandomPatch
{
    private static readonly (string Type, string Method)[] CorePresentationMethods =
    {
        ("SK.SK_Motes", "ThrowSmoke"),
        ("SK.ClusterPlant_BlackLotus", "ThrowPoisonSmoke"),
        ("SK.Events.Building_MechanoidTerraformer", "ComputeDrawingParameters"),
        ("SK.Apparel_PersonalNanoShield", "DrawWornExtras"),
        ("SK.Apparel_PowerHelmet", "DrawWornExtras"),
        ("SK.Apparel_PersonalNanoShield", "AbsorbedDamage"),
        ("SK.Apparel_PowerHelmet", "AbsorbedDamage"),
        ("SK.OpticEvasion", "AbsorbedDamage"),
        ("SK.PawnRenderNode_AnimalPartDynamic", "GraphicFor"),
        ("SK.PawnRenderSubWorker_ExtendedGraphic", "EditMaterialPropertyBlock"),
    };

    private static readonly (string Anchor, string Type, string Method)[] OptionalPresentationMethods =
    {
        ("AIRobot.MoteThrowHelper", "AIRobot.MoteThrowHelper", "ThrowBatteryXYZ"),
        ("AIRobot.MoteThrowHelper", "AIRobot.MoteThrowHelper", "ThrowNoRobotSign"),
        ("SK.ProjectileCE_Bullet_RL", "SK.Util", "ThrowSmokeForRocketsandMortars"),
        ("Flecker.CompFlecker", "Flecker.CompFlecker", "ThrowFleck"),
    };

    [ThreadStatic]
    private static Random presentationRandom;

    static bool Prepare() => TargetMethods().Any();

    static IEnumerable<MethodBase> TargetMethods()
    {
        var core = AccessTools.TypeByName("SK.SK_Motes")?.Assembly;
        if (core != null)
        {
            foreach (var (typeName, methodName) in CorePresentationMethods)
            {
                var type = core.GetType(typeName);
                if (type != null && AccessTools.DeclaredMethod(type, methodName) is { } method)
                    yield return method;
            }
        }

        foreach (var (anchor, typeName, methodName) in OptionalPresentationMethods)
        {
            var type = AccessTools.TypeByName(anchor)?.Assembly.GetType(typeName);
            if (type != null && AccessTools.DeclaredMethod(type, methodName) is { } method)
                yield return method;
        }

        if (AccessTools.TypeByName("SK.Events.IncidentWorker_PortalRaid") != null)
            foreach (var method in AccessTools.GetDeclaredMethods(typeof(FleckMaker)))
                if (method.Name is "ThrowHeatGlow" or "ThrowFireGlow" ||
                    (method.Name == "ThrowMetaPuffs" && method.GetParameters().Length == 1))
                    yield return method;
    }

    static void Prefix(out bool __state)
    {
        __state = false;
        if (Multiplayer.Client == null)
            return;

        // Use a separate seed so successive effects vary even when the simulation RNG is idle.
        Rand.PushState((presentationRandom ??= new Random()).Next());
        DeferredStackTracing.ignoreTraces++;
        __state = true;
    }

    static void Finalizer(bool __state)
    {
        if (!__state)
            return;

        DeferredStackTracing.ignoreTraces--;
        Rand.PopState();
    }

}
