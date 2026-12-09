using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal sealed class HskRelatedPawnSnapshot : IDisposable
{
    [ThreadStatic] private static HskRelatedPawnSnapshot current;
    private readonly HskRelatedPawnSnapshot previous;
    private readonly CustomXmlWriter writer;
    private readonly HskRelatedPawnReferences<Pawn> references = new();
    private readonly HskRelatedPawnReferences<Ideo> ideologies = new();
    private readonly List<Action> deferredTables = new();
    private bool writingDeferred;
    [ThreadStatic] private static int fragmentDepth;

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
        private static bool Prefix(ILoadReferenceable obj, string label)
        {
            if (current != null && current.writer == Scribe.saver.writer)
            {
                if (obj is Pawn pawn && label == "otherPawn")
                    current.references.Reference(pawn.thingIDNumber, pawn);
                if (obj is Ideo ideo)
                    current.ideologies.Reference(ideo.id, ideo);
            }
            // Sync fragments resolve external references against the multiplayer object directory.
            return fragmentDepth == 0 || current?.writer == Scribe.saver.writer || !Prefs.DevMode ||
                obj == null || Multiplayer.game == null ||
                !HskSnapshotReference.IsExternal(ScribeUtil.sharedCrossRefs.allObjectsByLoadID, obj.GetUniqueLoadID(), obj);
        }
    }

    [HarmonyPatch(typeof(ScribeUtil), nameof(ScribeUtil.WriteExposable))]
    private static class Fragment
    {
        private static void Prefix() => fragmentDepth++;
        private static void Finalizer() => fragmentDepth--;
    }

    [HarmonyPatch(typeof(DebugLoadIDsSavingErrorsChecker), nameof(DebugLoadIDsSavingErrorsChecker.RegisterDeepSaved))]
    private static class DeepSaved
    {
        private static void Prefix(object obj)
        {
            if (current == null || current.writer != Scribe.saver.writer) return;
            if (obj is Pawn pawn) current.references.DeepSaved(pawn.thingIDNumber, pawn);
            if (obj is Ideo ideo) current.ideologies.DeepSaved(ideo.id, ideo);
        }
    }

    [HarmonyPatch(typeof(IdeoManager), nameof(IdeoManager.ExposeData))]
    private static class IdeologyRemovalQueue
    {
        private static void Prefix(List<Ideo> ___ideos, ref List<Ideo> ___toRemove, out List<Ideo> __state)
        {
            __state = null;
            if (Scribe.mode != LoadSaveMode.Saving || current == null || current.writer != Scribe.saver.writer ||
                ___toRemove == null) return;
            __state = ___toRemove;
            ___toRemove = ___toRemove.Where(ideo => ideo != null && ___ideos.Contains(ideo)).ToList();
        }

        private static void Finalizer(ref List<Ideo> ___toRemove, List<Ideo> __state)
        {
            if (__state != null) ___toRemove = __state;
        }
    }

    [HarmonyPatch(typeof(RitualObligation), nameof(RitualObligation.ExposeData))]
    private static class RitualReferences
    {
        private static bool Prefix(RitualObligation __instance)
        {
            var snapshot = current;
            if (Scribe.mode != LoadSaveMode.Saving || snapshot == null || snapshot.writer != Scribe.saver.writer ||
                snapshot.writingDeferred) return true;
            var parent = snapshot.writer.current;
            snapshot.deferredTables.Add(() =>
            {
                snapshot.writer.current = parent;
                var saved = new RitualObligation();
                __instance.CopyTo(saved);
                saved.onlyForPawns = snapshot.references.OwnedReferences(saved.onlyForPawns);
                saved.targetA = KeepTarget(saved.targetA);
                saved.targetB = KeepTarget(saved.targetB);
                saved.targetC = KeepTarget(saved.targetC);
                saved.ExposeData();
            });
            return false;

            TargetInfo KeepTarget(TargetInfo target) => target.Thing is Pawn pawn && !snapshot.references.IsOwned(pawn)
                ? TargetInfo.Invalid : target;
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
        var ideoOwner = original["world"]?["ideoManager"]?["ideos"];
        try
        {
            do
            {
                references.Finish(WritePawn);
                ideologies.Finish(ideo =>
                {
                    if (ideoOwner == null) return;
                    writer.current = ideoOwner;
                    Scribe_Deep.Look(ref ideo, "li");
                    Log.Message($"HSK snapshot preserved referenced ideology {ideo.id} in ideoManager.");
                });
            } while (references.HasPending || ideologies.HasPending);
            writingDeferred = true;
            foreach (var write in deferredTables) write();
            deferredTables.Clear();
        }
        finally { writingDeferred = false; writer.current = original; }

        void WritePawn(Pawn pawn)
        {
            if (alive == null || pawn.Destroyed || pawn.Discarded || pawn.Dead || pawn.Spawned ||
                pawn.ParentHolder != null || Find.WorldPawns.Contains(pawn))
            {
                Log.Warning($"HSK unresolved related pawn {pawn.thingIDNumber}: spawned={pawn.Spawned} dead={pawn.Dead} destroyed={pawn.Destroyed} discarded={pawn.Discarded} holder={pawn.ParentHolder?.GetType().Name} world={Find.WorldPawns.Contains(pawn)}");
                return;
            }
            writer.current = alive;
            Scribe_Deep.Look(ref pawn, "li");
            Log.Message($"HSK snapshot preserved related pawn {pawn.thingIDNumber} in worldPawns.");
        }
    }
}
