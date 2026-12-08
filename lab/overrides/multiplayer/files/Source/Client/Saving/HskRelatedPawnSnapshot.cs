using System;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client;

internal sealed class HskRelatedPawnSnapshot : IDisposable
{
    [ThreadStatic] private static HskRelatedPawnSnapshot current;
    private readonly HskRelatedPawnSnapshot previous;
    private readonly CustomXmlWriter writer;
    private readonly HskRelatedPawnReferences<Pawn> references = new();

    internal HskRelatedPawnSnapshot(CustomXmlWriter writer)
    {
        this.writer = writer;
        previous = current;
        current = this;
    }

    public void Dispose() => current = previous;

    [HarmonyPatch(typeof(DebugLoadIDsSavingErrorsChecker), nameof(DebugLoadIDsSavingErrorsChecker.RegisterReferenced))]
    private static class Referenced
    {
        private static void Prefix(ILoadReferenceable obj, string label)
        {
            if (current != null && obj is Pawn pawn && label == "otherPawn" && current.writer == Scribe.saver.writer)
                current.references.Reference(pawn.thingIDNumber, pawn);
        }
    }

    [HarmonyPatch(typeof(DebugLoadIDsSavingErrorsChecker), nameof(DebugLoadIDsSavingErrorsChecker.RegisterDeepSaved))]
    private static class DeepSaved
    {
        private static void Prefix(object obj)
        {
            if (current != null && obj is Pawn pawn && current.writer == Scribe.saver.writer)
                current.references.DeepSaved(pawn.thingIDNumber);
        }
    }

    internal void WriteMissing()
    {
        var original = writer.current;
        var alive = original["world"]?["worldPawns"]?["pawnsAlive"];
        try
        {
            references.Finish(pawn =>
            {
                if (alive == null || pawn.Destroyed || pawn.Discarded || pawn.Dead || pawn.Spawned ||
                    pawn.ParentHolder != null || Find.WorldPawns.Contains(pawn))
                {
                    Log.Warning($"HSK unresolved related pawn {pawn.thingIDNumber}: spawned={pawn.Spawned} dead={pawn.Dead} destroyed={pawn.Destroyed} discarded={pawn.Discarded} holder={pawn.ParentHolder?.GetType().Name} world={Find.WorldPawns.Contains(pawn)}");
                    return;
                }
                // Use the ordinary world-pawn load path. Other references, including Work Tab keys, keep the original ID.
                writer.current = alive;
                Scribe_Deep.Look(ref pawn, "li");
                Log.Message($"HSK snapshot preserved related pawn {pawn.thingIDNumber} in worldPawns.");
            });
        }
        finally { writer.current = original; }
    }
}
