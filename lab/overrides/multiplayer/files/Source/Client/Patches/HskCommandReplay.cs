using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskCommandReplay
{
    internal static Designator ForWire(Designator original)
    {
        if (original is Designator_Build build && original.GetType().FullName == "ArchitectSense.Designator_SubCategoryItem")
            return new Designator_Build(build.PlacingDef) { placingRot = build.placingRot, stuffDef = build.stuffDef, sourcePrecept = build.sourcePrecept };
        return original;
    }

    [HarmonyPatch(typeof(PawnDiedOrDownedThoughtsUtility), "AppendThoughts_Relations")]
    internal static class RelationRoster
    {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var roster = AccessTools.PropertyGetter(typeof(PawnsFinder), "AllMapsCaravansAndTravelingTransportPods_Alive");
            foreach (var op in instructions)
            {
                yield return op;
                if (op.Calls(roster))
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(RelationRoster), nameof(Snapshot)));
            }
        }
        internal static List<Pawn> Snapshot(List<Pawn> pawns) => new(pawns);
    }
}
