using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client;

internal sealed class HskRelatedPawnSnapshot : IDisposable
{
    [ThreadStatic] private static HskRelatedPawnSnapshot current;
    private readonly HskRelatedPawnSnapshot previous;
    private readonly CustomXmlWriter writer;
    private readonly HskRelatedPawnReferences<Pawn> references = new();
    private readonly List<Action> deferredTables = new();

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
                current.references.DeepSaved(pawn.thingIDNumber, pawn);
        }
    }

    [HarmonyPatch]
    private static class WorkPriorities
    {
        static MethodBase TargetMethod() => AccessTools.TypeByName("WorkTab.PriorityManager") is { } manager
            ? AccessTools.DeclaredMethod(manager, "ExposeData") : null;
        static bool Prepare() => TargetMethod() != null;

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var op in instructions)
            {
                if (op.operand is MethodInfo method && method.DeclaringType == typeof(Scribe_Collections) &&
                    method.Name == "Look" && method.IsGenericMethod && method.GetParameters().Length == 9 &&
                    method.GetGenericArguments() is { Length: 2 } args && args[0] == typeof(Pawn) &&
                    args[1].FullName == "WorkTab.PawnPriorityTracker")
                    op.operand = AccessTools.DeclaredMethod(typeof(WorkPriorities), nameof(Look)).MakeGenericMethod(args[1]);
                yield return op;
            }
        }

        private static void Look<T>(ref Dictionary<Pawn, T> table, string label, LookMode keyMode, LookMode valueMode,
            ref List<Pawn> keys, ref List<T> values, bool logNullErrors, bool saveDestroyedKeys, bool saveDestroyedValues)
        {
            var snapshot = current;
            if (Scribe.mode != LoadSaveMode.Saving || snapshot == null || snapshot.writer != Scribe.saver.writer)
            {
                Scribe_Collections.Look(ref table, label, keyMode, valueMode, ref keys, ref values,
                    logNullErrors, saveDestroyedKeys, saveDestroyedValues);
                return;
            }

            // Game components precede maps and world objects. Write this index after all pawn owners are known.
            var parent = snapshot.writer.current;
            var priorities = table;
            snapshot.deferredTables.Add(() =>
            {
                snapshot.writer.current = parent;
                var owned = snapshot.references.OwnedEntries(priorities);
                if (owned != null && owned.Count < priorities.Count)
                    Log.Message($"HSK snapshot omitted {priorities.Count - owned.Count} Work Tab priority entries for unsaved pawns.");
                List<Pawn> savedKeys = null;
                List<T> savedValues = null;
                Scribe_Collections.Look(ref owned, label, keyMode, valueMode, ref savedKeys, ref savedValues,
                    logNullErrors, saveDestroyedKeys, saveDestroyedValues);
            });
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
            foreach (var write in deferredTables) write();
            deferredTables.Clear();
        }
        finally { writer.current = original; }
    }
}
