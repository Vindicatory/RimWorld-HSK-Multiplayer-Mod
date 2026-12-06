using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace Multiplayer.Client;

internal static class HskSnapOutTestObservation
{
    private static HskFullGameplay observingAttempt;
    private static MethodInfo Method(string type, string name) =>
        AccessTools.TypeByName("SnapOut." + type) is { } target ? AccessTools.DeclaredMethod(target, name) : null;

    private static HskFullGameplay Counselor(JobDriver driver) =>
        HskCommandScenarios.ActiveFixtures is { } fixtures &&
        ReferenceEquals(fixtures.ExtraFixtures.GetValueOrDefault("snap-out-counselor"), driver.pawn) ? fixtures : null;

    [HarmonyPatch]
    private static class DriverToils
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var type in new[] { "JobDriver_CalmDown", "JobDriver_GoToSafety", "JobDriver_SnappingOut", "JobDriver_ActuallyRecover" })
                if (Method(type, "MakeNewToils") is { } method)
                    yield return method;
        }

        static void Postfix(JobDriver __instance, MethodBase __originalMethod)
        {
            if (HskCommandScenarios.ActiveFixtures is not { } fixtures) return;
            if (Counselor(__instance) != null)
                fixtures.SnapOutCalmObservations[__originalMethod] = "created";
            if (ReferenceEquals(fixtures.ExtraFixtures.GetValueOrDefault("snap-out-safety-driver"), __instance.pawn) ||
                ReferenceEquals(fixtures.ExtraFixtures.GetValueOrDefault("snap-out-recovery-driver"), __instance.pawn))
                fixtures.SnapOutDriverObservations.Add((__instance.pawn, __originalMethod));
        }
    }

    [HarmonyPatch]
    private static class Reserve
    {
        static bool Prepare() => TargetMethod() != null;
        static MethodBase TargetMethod() => Method("JobDriver_CalmDown", "TryMakePreToilReservations");
        static void Postfix(JobDriver __instance, MethodBase __originalMethod, bool __result)
        {
            if (__result && Counselor(__instance) is { } fixtures)
                fixtures.SnapOutCalmObservations[__originalMethod] = "reserved";
        }
    }

    [HarmonyPatch]
    private static class Calm
    {
        static bool Prepare() => TargetMethod() != null;
        static MethodBase TargetMethod() => Method("JobDriver_CalmDown", "AttemptCalm");
        static void Postfix(JobDriver __instance, MethodBase __originalMethod, Toil __result)
        {
            if (__result?.initAction is not { } action || Counselor(__instance) is not { } fixtures)
                return;
            __result.initAction = () =>
            {
                var previous = observingAttempt;
                observingAttempt = fixtures;
                try
                {
                    action();
                    fixtures.SnapOutCalmObservations[__originalMethod] = "attempted";
                }
                finally { observingAttempt = previous; }
            };
        }
    }

    [HarmonyPatch]
    private static class Formula
    {
        static bool Prepare() => TargetMethod() != null;
        static MethodBase TargetMethod() => Method("SnapUtils", "DoFormula");
        static void Postfix(MethodBase __originalMethod, float __result)
        {
            if (observingAttempt != null)
                observingAttempt.SnapOutCalmObservations[__originalMethod] = FormattableString.Invariant($"{__result:R}");
        }
    }

    [HarmonyPatch]
    private static class Message
    {
        static bool Prepare() => TargetMethod() != null;
        static MethodBase TargetMethod() => Method("SnapUtils", "GetCalmingMessage");
        static void Postfix(MethodBase __originalMethod, string __result)
        {
            if (observingAttempt != null && !string.IsNullOrWhiteSpace(__result))
                observingAttempt.SnapOutCalmObservations[__originalMethod] = "selected";
        }
    }
}
