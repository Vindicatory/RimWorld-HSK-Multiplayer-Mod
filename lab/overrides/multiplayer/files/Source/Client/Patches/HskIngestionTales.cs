using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Multiplayer.Client.Util;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch(typeof(Thing), nameof(Thing.Ingested))]
internal static class HskIngestionTales
{
    [ThreadStatic] private static Thing food;
    [ThreadStatic] private static Pawn eater;
    [ThreadStatic] private static bool recordingTale;

    private static bool SharedGame => Multiplayer.Client != null || Multiplayer.reloading;

    private static void Prefix(Thing __instance, Pawn ingester, out (Thing Food, Pawn Eater, bool Tale) __state)
    {
        __state = (food, eater, recordingTale);
        (food, eater, recordingTale) = (__instance, ingester, false);
    }

    private static void Finalizer((Thing Food, Pawn Eater, bool Tale) __state) =>
        (food, eater, recordingTale) = __state;

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
        HskIngestionTaleRules.Rewrite(instructions,
            AccessTools.PropertyGetter(typeof(Pawn), nameof(Pawn.IsColonist)),
            AccessTools.DeclaredMethod(typeof(TaleRecorder), nameof(TaleRecorder.RecordTale)),
            AccessTools.DeclaredMethod(typeof(HskIngestionTales), nameof(IsSharedColonist)),
            AccessTools.DeclaredMethod(typeof(HskIngestionTales), nameof(RecordTale)));

    private static bool IsSharedColonist(Pawn pawn) => SharedGame ? Eligible(pawn) : pawn.IsColonist;

    private static bool Eligible(Pawn pawn) => HskIngestionTaleRules.IsColonist(
        pawn.Faction is { IsPlayer: true }, pawn.RaceProps.Humanlike, pawn.IsMutant, !pawn.IsSlave || pawn.guest.SlaveIsSecure);

    private static Tale RecordTale(TaleDef def, object[] args)
    {
        if (!SharedGame || def != TaleDefOf.AteRawHumanlikeMeat || args is not { Length: > 0 } ||
            args[0] is not Pawn pawn)
            return TaleRecorder.RecordTale(def, args);

        // TaleRecorder also evaluates colonist-only tales against the active player faction.
        using var faction = MpScope.PushFaction(pawn.Faction);
        recordingTale = true;
        try { return TaleRecorder.RecordTale(def, args); }
        finally { recordingTale = false; }
    }

    internal static string TraceContext()
    {
        if (eater == null || food == null) return null;
        bool humanlikeFood = food is Corpse corpse ? corpse.InnerPawn?.RaceProps.Humanlike == true :
            FoodUtility.IsHumanlikeCorpseOrHumanlikeMeat(food, food.def);
        return $"ingest pawn={eater.thingIDNumber} food={food.def.defName}#{food.thingIDNumber} " +
            $"corpsePawn={(food as Corpse)?.InnerPawn?.thingIDNumber ?? -1} " +
            $"pawnFaction={eater.Faction?.loadID ?? -1} contextFaction={Faction.OfPlayer?.loadID ?? -1} " +
            $"colonist={eater.IsColonist}/{Eligible(eater)} rawHumanlike={humanlikeFood} recordingTale={recordingTale}";
    }
}
