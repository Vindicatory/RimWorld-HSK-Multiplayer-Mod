using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Multiplayer.Client.Desyncs;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskPresentationRandomPatch
{
    private static readonly (string Type, string Method)[] PresentationMethods =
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

    [ThreadStatic]
    private static Random presentationRandom;

    static bool Prepare() => AccessTools.TypeByName("SK.SK_Motes") != null;

    static IEnumerable<MethodBase> TargetMethods()
    {
        var core = AccessTools.TypeByName("SK.SK_Motes")?.Assembly;
        if (core == null)
            yield break;

        foreach (var (typeName, methodName) in PresentationMethods)
        {
            var type = core.GetType(typeName);
            if (type != null && AccessTools.DeclaredMethod(type, methodName) is { } method)
                yield return method;
        }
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
