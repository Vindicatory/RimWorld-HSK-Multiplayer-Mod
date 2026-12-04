using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskHospitalityJobContext
{
    private static readonly Type forbidPatch = AccessTools.TypeByName("Hospitality.Patches.ForbidUtility_Patch");
    private static readonly Type forbiddenPatch = AccessTools.TypeByName("Hospitality.Patches.ForbidUtility_Patch+IsForbidden");
    private static readonly AccessTools.FieldRef<Pawn> toilWorker = Bind<Pawn>(forbidPatch, "currentToilWorker");
    private static readonly AccessTools.FieldRef<bool> politicallyProper = Bind<bool>(forbiddenPatch, "checkPoliticallyProper");
    private static MethodInfo nurseJob => AccessTools.TypeByName("RimWorld.JoyGiver_SocialRelax") is { } type
        ? AccessTools.DeclaredMethod(type, "TryFindIngestibleToNurse")
        : null;

    [ThreadStatic]
    private static int driverDepth;

    private readonly record struct JobContext(bool DriverTick, Pawn Worker, bool PoliticallyProper);
    private static bool SharedGame => Multiplayer.Client != null || Multiplayer.reloading;

    private static AccessTools.FieldRef<T> Bind<T>(Type type, string name) =>
        type != null && AccessTools.Field(type, name) is { } field ? AccessTools.StaticFieldRefAccess<T>(field) : null;

    static bool Prepare() => TargetMethods().Any();

    static IEnumerable<MethodBase> TargetMethods()
    {
        if (toilWorker != null)
            foreach (string name in new[] { nameof(JobDriver.DriverTick), "DriverTickInterval", "TryActuallyStartNextToil" })
                if (AccessTools.DeclaredMethod(typeof(JobDriver), name) is { } driverMethod)
                    yield return driverMethod;
        if (politicallyProper != null && nurseJob is { } socialMethod)
            yield return socialMethod;
    }

    [HarmonyPriority(Priority.First)]
    static void Prefix(object __instance, out JobContext? __state)
    {
        __state = null;
        if (!SharedGame)
            return;

        if (__instance is JobDriver driver)
        {
            __state = new JobContext(true, toilWorker(), false);
            driverDepth++;
            toilWorker() = driver.pawn;
        }
        else
        {
            __state = new JobContext(false, null, politicallyProper());
            politicallyProper() = false;
        }
    }

    [HarmonyPriority(Priority.Last)]
    static void Finalizer(JobContext? __state)
    {
        if (__state is not { } context)
            return;

        if (context.DriverTick)
        {
            toilWorker() = context.Worker;
            driverDepth--;
        }
        else
            politicallyProper() = context.PoliticallyProper;
    }

    [HarmonyPatch]
    internal static class IgnoreStaleWorker
    {
        static bool Prepare() => toilWorker != null && TargetMethod() != null;

        static MethodBase TargetMethod() =>
            AccessTools.TypeByName("Hospitality.Patches.ForbidUtility_Patch+SetForbidden") is { } patch
                ? AccessTools.DeclaredMethod(patch, "Prefix", new[] { typeof(bool) })
                : null;

        static bool Prefix(ref bool __result)
        {
            if (!SharedGame || driverDepth != 0)
                return true;

            // The Hospitality prefix may only veto forbidding while a guest's toil is active.
            __result = true;
            return false;
        }
    }
}
