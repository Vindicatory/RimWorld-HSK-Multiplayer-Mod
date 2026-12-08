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

    private static Random PresentationRandom => presentationRandom ??= new Random();
    private static bool SharedGame => Multiplayer.Client != null || Multiplayer.reloading;

    static bool Prepare() => TargetMethods().Any();

    static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.DeclaredMethod(typeof(CompShield), "Break");
        yield return AccessTools.DeclaredMethod(typeof(CompShield), "AbsorbedDamage");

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
        if (!SharedGame)
            return;

        // Use a separate seed so successive effects vary even when the simulation RNG is idle.
        Rand.PushState(PresentationRandom.Next());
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

    [HarmonyPatch(typeof(GeneSet), nameof(GeneSet.Label), MethodType.Getter)]
    internal static class GeneSetName
    {
        static void Prefix(GeneSet __instance, string ___name, out bool __state)
        {
            __state = SharedGame && string.IsNullOrEmpty(___name);
            if (!__state) return;
            // Trade, caravans and transporters compare these cached labels when grouping cargo.
            int seed = 17;
            foreach (var gene in __instance.GenesListForReading)
                seed = unchecked(seed * 31 + gene.shortHash);
            Rand.PushState(seed);
            DeferredStackTracing.ignoreTraces++;
        }

        static void Finalizer(bool __state) => HskPresentationRandomPatch.Finalizer(__state);
    }

    [HarmonyPatch]
    internal static class PawnSilhouette
    {
        static bool Prepare() => TargetMethod() != null;

        static MethodBase TargetMethod() => AccessTools.TypeByName("Verse.Graphic_PawnBodySilhouette") is { } graphic &&
            AccessTools.Field(graphic, "lastPawn") != null ? AccessTools.DeclaredMethod(graphic, "DrawWorker") : null;

        static bool Prefix(Thing thing, Pawn ___lastPawn)
        {
            if (!SharedGame || thing is not Mote mote)
                return true;
            var pawn = mote.link1.Target.Thing switch
            {
                Corpse corpse => corpse.InnerPawn ?? ___lastPawn,
                Pawn linked => linked,
                _ => ___lastPawn,
            };
            var renderer = pawn?.Drawer?.renderer;
            return renderer?.renderTree?.Resolved == true && renderer.BodyGraphic != null;
        }
    }

    [HarmonyPatch(typeof(SnowGrid), "CheckVisualOrPathCostChange")]
    internal static class SnowMeshRefresh
    {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var sharedRoll = AccessTools.PropertyGetter(typeof(Rand), nameof(Rand.Value));
            var renderRoll = AccessTools.DeclaredMethod(typeof(SnowMeshRefresh), nameof(RenderRoll));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(sharedRoll))
                    instruction.operand = renderRoll;
                yield return instruction;
            }
        }

        // The roll only decides when to refresh the snow and thing meshes.
        private static float RenderRoll() => SharedGame ? (float)PresentationRandom.NextDouble() : Rand.Value;
    }
}
