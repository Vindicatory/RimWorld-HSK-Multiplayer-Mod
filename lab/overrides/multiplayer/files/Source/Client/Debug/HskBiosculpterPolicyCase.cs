using System.Collections.Generic;
using System.Linq;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    internal sealed record AgeReversalFixture(int PodId, int PawnId, int IdeoId, int TemporaryIdeoId,
        int? TunedPawnId, int TunedTicks, bool WasAutomatic);

    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void SetAgeReversalFixture(bool create)
    {
        if (!Multiplayer.ExecutingCmds || !HskFullQuicktest.Active || ActiveFixtures is not { } fixtures ||
            Multiplayer.MapContext is not { } map) return;
        if (!create)
        {
            ClearAgeReversalFixture(fixtures, map);
            return;
        }
        if (fixtures.AgeReversalTest != null || fixtures.ExtraFixtures["mp-controls-pod"].TryGetComp<CompBiosculpterPod>() is not { } pod ||
            fixtures.ExtraFixtures["mp-controls-pod-occupant"] is not Pawn { Ideo: { } original } pawn) return;

        var temporary = new Ideo { id = Find.UniqueIDsManager.GetNextIdeoID() };
        original.CopyTo(temporary);
        temporary.name = "Quicktest age reversal";
        temporary.initialPlayerIdeo = false;
        if (!temporary.HasPrecept(PreceptDefOf.AgeReversal_Demanded))
            temporary.AddPrecept(PreceptMaker.MakePrecept(PreceptDefOf.AgeReversal_Demanded), init: true);
        Find.IdeoManager.Add(temporary);
        fixtures.AgeReversalTest = new AgeReversalFixture(pod.parent.thingIDNumber, pawn.thingIDNumber, original.id, temporary.id,
            pod.biotunedTo?.thingIDNumber, pod.biotunedCountdownTicks, pod.autoAgeReversal);
        pawn.ideo.SetIdeo(temporary);
        pod.SetBiotuned(pawn);
        pod.autoAgeReversal = false;
    }

    internal static void ClearAgeReversalFixture(HskFullGameplay fixtures, Map map)
    {
        if (fixtures.AgeReversalTest is not { } state) return;
        Pawn GetPawn(int id) => map.mapPawns.AllPawnsSpawned.FirstOrDefault(pawn => pawn.thingIDNumber == id);
        var ideos = Find.IdeoManager.IdeosListForReading;
        if (GetPawn(state.PawnId) is { } pawn && ideos.FirstOrDefault(ideo => ideo.id == state.IdeoId) is { } original)
            pawn.ideo.SetIdeo(original);
        if (map.listerThings.AllThings.FirstOrDefault(thing => thing.thingIDNumber == state.PodId)?.TryGetComp<CompBiosculpterPod>() is { } pod)
        {
            pod.SetBiotuned(state.TunedPawnId is int id ? GetPawn(id) : null);
            pod.biotunedCountdownTicks = state.TunedTicks;
            pod.autoAgeReversal = state.WasAutomatic;
        }
        if (ideos.FirstOrDefault(ideo => ideo.id == state.TemporaryIdeoId) is { } temporary) Find.IdeoManager.Remove(temporary);
        fixtures.AgeReversalTest = null;
    }

    private sealed partial class Run
    {
        private Prepared BiosculpterAgeReversalPolicy()
        {
            if (ControlFixture("pod") is not { Spawned: true } building || building.TryGetComp<CompBiosculpterPod>() is not { Occupant: null } pod ||
                ControlFixture("pod-occupant") is not Pawn { Spawned: true, Ideo: { } original } pawn || !CompBiosculpterPod.CanAgeReverse(pawn))
                return Prepared.Skip("no-vacant-biosculpter-and-adult-pawn");
            var setup = Command(typeof(HskCommandScenarios), nameof(SetAgeReversalFixture));
            var originalTuning = pod.biotunedTo;
            bool originalPolicy = pod.AutoAgeReversal;
            colonyCleanup.Add((() => fixtures.AgeReversalTest != null, () => ClearAgeReversalFixture(fixtures, map)));
            var steps = new Queue<Step>();
            steps.Enqueue(InvokeStep(0, null, setup, () => new object[] { true }, () => (pod.biotunedTo == pawn &&
                pawn.Ideo != original && pawn.Ideo.HasPrecept(PreceptDefOf.AgeReversal_Demanded) && !pod.AutoAgeReversal).ToString(), "True"));
            steps.Enqueue(DeviceGizmo(1, building, pod, "<CompGetGizmosExtra>b__91_5", pod.CompGetGizmosExtra,
                () => (pod.AutoAgeReversal && pod.biotunedTo == pawn).ToString(), "True"));
            steps.Enqueue(DeviceGizmo(0, building, pod, "<CompGetGizmosExtra>b__91_5", pod.CompGetGizmosExtra,
                () => (!pod.AutoAgeReversal && pod.biotunedTo == pawn).ToString(), "True"));
            steps.Enqueue(InvokeStep(0, null, setup, () => new object[] { false }, () => (pawn.Ideo == original &&
                pod.biotunedTo == originalTuning && pod.AutoAgeReversal == originalPolicy && fixtures.AgeReversalTest == null).ToString(), "True"));
            return new Prepared(steps, building.thingIDNumber);
        }
    }
}
