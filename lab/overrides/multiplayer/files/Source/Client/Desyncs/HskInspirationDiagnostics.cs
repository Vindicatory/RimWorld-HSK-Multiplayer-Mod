using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Desyncs;

[HarmonyPatch(typeof(InspirationHandler), "CheckStartRandomInspiration")]
internal static class HskInspirationDiagnostics
{
    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var inspired = AccessTools.PropertyGetter(typeof(InspirationHandler), nameof(InspirationHandler.Inspired));
        var awake = AccessTools.PropertyGetter(typeof(PawnCapacitiesHandler), nameof(PawnCapacitiesHandler.CanBeAwake));
        var days = AccessTools.PropertyGetter(typeof(InspirationHandler), "StartInspirationMTBDays");
        foreach (var instruction in instructions)
        {
            yield return instruction;
            string observer = instruction.Calls(inspired) ? nameof(ObserveInspired)
                : instruction.Calls(awake) ? nameof(ObserveAwake)
                : instruction.Calls(days) ? nameof(ObserveDays) : null;
            if (observer == null)
                continue;
            yield return new CodeInstruction(OpCodes.Ldarg_0);
            yield return CodeInstruction.Call(typeof(HskInspirationDiagnostics), observer);
        }
    }

    private static bool ObserveInspired(bool value, InspirationHandler handler)
    {
        if (value && HskCandidateDiagnostics.Collecting)
            HskCandidateDiagnostics.Observe($"inspiration={handler.pawn.thingIDNumber} already-inspired");
        return value;
    }

    private static bool ObserveAwake(bool value, InspirationHandler handler)
    {
        if (!value && HskCandidateDiagnostics.Collecting)
            HskCandidateDiagnostics.Observe($"inspiration={handler.pawn.thingIDNumber} cannot-be-awake");
        return value;
    }

    private static float ObserveDays(float days, InspirationHandler handler)
    {
        if (HskCandidateDiagnostics.Collecting)
            HskCandidateDiagnostics.Observe(FormattableString.Invariant(
                $"inspiration={handler.pawn.thingIDNumber} mood={handler.pawn.needs?.mood?.CurLevel:R} days={days:R}"));
        return days;
    }

    [HarmonyPatch(typeof(Need_Mood), nameof(Need_Mood.NeedInterval))]
    private static class MoodInterval
    {
        static void Prefix(Need_Mood __instance, out float? __state) =>
            __state = HskCandidateDiagnostics.Collecting ? __instance.CurLevel : null;

        static void Postfix(Need_Mood __instance, Pawn ___pawn, float ___lastInstantMood, int ___lastInstantMoodCheckTick, float? __state)
        {
            if (__state is { } before && before != __instance.CurLevel && HskCandidateDiagnostics.Collecting)
                HskCandidateDiagnostics.Observe(FormattableString.Invariant(
                    $"mood-interval={___pawn.thingIDNumber} before={before:R} after={__instance.CurLevel:R} instant={___lastInstantMood:R} instant-tick={___lastInstantMoodCheckTick}"));
        }
    }
}
