using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn), new[] { typeof(PawnGenerationRequest) })]
internal static class HskStarterPawnKindScope
{
    private sealed class Defaults(PawnKindDef kind)
    {
        private readonly FactionDef faction = kind.defaultFactionType;
        private readonly FloatRange apparelMoney = kind.apparelMoney;
        private readonly List<string> apparelTags = kind.apparelTags;
        private readonly List<ThingDef> apparelRequired = kind.apparelRequired;
        private readonly FloatRange weaponMoney = kind.weaponMoney;
        private readonly List<string> weaponTags = kind.weaponTags;
        private readonly ThingStyleDef weaponStyle = kind.weaponStyleDef;
        private readonly FloatRange techHediffsMoney = kind.techHediffsMoney;
        private readonly List<string> techHediffsTags = kind.techHediffsTags;
        private readonly float techHediffsChance = kind.techHediffsChance;
        private readonly List<ThingDef> techHediffsRequired = kind.techHediffsRequired;

        internal void Restore()
        {
            kind.defaultFactionType = faction;
            kind.apparelMoney = apparelMoney;
            kind.apparelTags = apparelTags;
            kind.apparelRequired = apparelRequired;
            kind.weaponMoney = weaponMoney;
            kind.weaponTags = weaponTags;
            kind.weaponStyleDef = weaponStyle;
            kind.techHediffsMoney = techHediffsMoney;
            kind.techHediffsTags = techHediffsTags;
            kind.techHediffsChance = techHediffsChance;
            kind.techHediffsRequired = techHediffsRequired;
        }
    }

    static bool Prepare() => AccessTools.TypeByName("SK.GeneratePawn_DefaultXenotypeRace_Patch") != null;

    [HarmonyPriority(Priority.First)]
    static void Prefix(PawnGenerationRequest request, out List<Defaults> __state)
    {
        __state = null;
        if (!ModLister.BiotechInstalled || request.ForcedXenotype == null ||
            !request.Context.Includes(PawnGenerationContext.PlayerStarter))
            return;

        // Core_SK can substitute a different kind from the database or the scenario before applying its overrides.
        // The first starting pawns can be generated before a multiplayer session exists.
        var kinds = DefDatabase<PawnKindDef>.AllDefsListForReading;
        var original = request.KindDef;
        __state = new List<Defaults>(kinds.Count + 1);
        foreach (var kind in kinds)
            __state.Add(new Defaults(kind));
        if (original != null && !kinds.Contains(original))
            __state.Add(new Defaults(original));
    }

    [HarmonyPriority(Priority.Last)]
    static void Finalizer(List<Defaults> __state)
    {
        if (__state == null)
            return;
        foreach (var defaults in __state)
            defaults.Restore();
    }
}
