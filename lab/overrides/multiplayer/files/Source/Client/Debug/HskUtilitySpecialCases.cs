using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Multiplayer.Client.AsyncTime;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private Prepared PrepareSnapOutOrder()
        {
            var giver = DefDatabase<WorkGiverDef>.GetNamedSilentFail("SnapOut_CalmPawnDownWorkgiver")?.Worker as WorkGiver_Scanner;
            if (giver == null || OrderFixture("snap-out-counselor") is not Pawn counselor ||
                OrderFixture("snap-out-pawn") is not Pawn { InMentalState: true } subject)
                return Prepared.Skip("no-snap-out-order-fixture");
            var entry = Command(typeof(Pawn_JobTracker), "TryTakeOrderedJob");
            Action Resolve()
            {
                var job = giver.JobOnThing(counselor, subject, forced: true);
                return job == null ? null : () => counselor.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }
            string Read() => counselor.CurJob is { } job && job.def.defName == "SnapOut_CalmDownJob" &&
                job.targetA.Thing == subject && counselor.jobs.curDriver?.GetType().FullName == "SnapOut.JobDriver_CalmDown"
                ? $"{subject.thingIDNumber}/{map.reservationManager.ReservedBy(subject, counselor, job)}"
                : "missing-calm-order";
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[1], counselor.jobs, entry, Resolve, Read, $"{subject.thingIDNumber}/True", () =>
                {
                    fixtures.SnapOutAttemptProbe = new HskMapEventProbe(map.AsyncTime().mapTicks,
                        subject.mindState.lastAssignedInteractTime);
                    return $"snap-out-subject={subject.thingIDNumber}";
                }),
            }), counselor.thingIDNumber);
        }

        private Prepared PrepareCampOrder()
        {
            var caravan = fixtures.TestCaravan;
            if (caravan == null || !caravan.Spawned || caravan.PawnsListForReading.Count != 1)
                return Prepared.Skip("no-camp-caravan-fixture");
            var utility = AccessTools.TypeByName("Syrchalis_SetUpCamp.SetUpCamp_Utility");
            var campOrder = Command(utility, "Camp");
            var makeGizmo = AccessTools.Method(utility, "SetUpCampCommand");
            var pawn = caravan.PawnsListForReading[0];
            int tile = caravan.Tile;
            MapParent Camp() => Find.WorldObjects.MapParentAt(tile);
            Action Control() => makeGizmo.Invoke(null, new object[] { caravan }) is Command_Action { Disabled: false } gizmo ? gizmo.action : null;
            if (Control() == null) return Prepared.Skip("camp-command-unavailable");
            bool Ready() => Camp()?.Map != null && pawn.Spawned;
            string Read() => Camp() is { } camp && camp.GetType().FullName == "Syrchalis_SetUpCamp.CaravanCamp" &&
                camp.Faction == Faction.OfPlayer && camp.Map != null && pawn.Map == camp.Map && !caravan.Spawned
                ? $"{tile}/{pawn.thingIDNumber}" : "missing-camp-or-occupant";
            string EvidenceAndCleanup()
            {
                var camp = Camp();
                var campMap = camp.Map;
                string evidence = $"camp={camp.ID}/{campMap.uniqueID}/{campMap.Size}";
                pawn.Destroy(DestroyMode.Vanish);
                Current.Game.CurrentMap = map;
                Current.Game.DeinitAndRemoveMap(campMap, false);
                if (camp.Spawned) camp.Destroy();
                return evidence;
            }
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[0], null, campOrder, Control, Read, $"{tile}/{pawn.thingIDNumber}", EvidenceAndCleanup, Ready: Ready),
            }), pawn.thingIDNumber);
        }
    }
}
