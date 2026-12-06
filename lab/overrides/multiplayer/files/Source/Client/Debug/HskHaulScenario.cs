using System;
using System.Linq;
using Multiplayer.Client.AsyncTime;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Client;

internal sealed class HskHaulScenario(Map map, Pawn pawn, Thing item, IntVec3 destination, WorkGiver_Scanner giver, JobDef haul)
{
    internal const string CommandName = "inventory-haul-command";
    internal const string LiveName = "inventory-haul-delivery";
    internal const string StockpileLabel = "HSK test haul stockpile";
    internal const string PawnNick = "HSK Test Hauler";
    internal const string ItemDefName = "ChunkSlagSteel";
    internal static readonly IntVec3 ItemOffset = new(-5, 0, 0);
    internal static readonly IntVec3 PawnOffset = new(-4, 0, 0);

    private readonly HskHaulProgress progress = new();
    private bool fled;
    internal Pawn_JobTracker Tracker => pawn.jobs;
    internal int ThingId => item.thingIDNumber;

    internal static HskHaulScenario FromFixture(Map map, out string reason)
    {
        var giver = DefDatabase<WorkGiverDef>.GetNamedSilentFail("HaulToInventory")?.Worker as WorkGiver_Scanner;
        var haul = DefDatabase<JobDef>.GetNamedSilentFail("HaulToInventory");
        if (giver == null || haul == null)
        {
            reason = "pick-up-and-haul-unavailable";
            return null;
        }

        var stockpile = map.zoneManager.AllZones.OfType<Zone_Stockpile>()
            .FirstOrDefault(zone => zone.label == StockpileLabel && zone.cells.Count == 1);
        var pawn = map.mapPawns.FreeColonistsSpawned
            .FirstOrDefault(candidate => candidate.Name is NameTriple { Nick: PawnNick });
        if (stockpile == null || pawn == null)
        {
            reason = "place-haul-test-fixture";
            return null;
        }

        var destination = stockpile.cells[0];
        var source = destination + ItemOffset;
        if (!source.InBounds(map))
        {
            reason = "haul-fixture-out-of-bounds";
            return null;
        }
        var item = source.GetThingList(map)
            .FirstOrDefault(thing => thing.def.defName == ItemDefName && thing.stackCount == 1);
        if (item == null || destination.GetThingList(map).Any(thing => thing.def == item.def))
        {
            reason = "reload-fresh-haul-fixture";
            return null;
        }
        if (pawn.Drafted || pawn.Downed || pawn.InMentalState)
        {
            reason = "haul-test-pawn-unavailable";
            return null;
        }

        reason = null;
        return new HskHaulScenario(map, pawn, item, destination, giver, haul);
    }

    internal static HskHaulScenario For(Map map, Pawn pawn, Thing item, IntVec3 destination) =>
        new(map, pawn, item, destination, (WorkGiver_Scanner)DefDatabase<WorkGiverDef>.GetNamed("HaulToInventory").Worker,
            DefDatabase<JobDef>.GetNamed("HaulToInventory"));

    internal Action ResolveOrder()
    {
        // Use the work scanner and prioritized order entry used by the right-click menu.
        var job = giver.JobOnThing(pawn, item, forced: true);
        if (job?.def != haul)
        {
            Log.Warning($"HSK haul fixture rejected: job={job?.def?.defName ?? "none"} item={item.def.defName}/{item.thingIDNumber} " +
                $"spawned={item.Spawned} forbidden={item.IsForbidden(pawn)} reserve={pawn.CanReserve(item)} " +
                $"reach-item={pawn.CanReach(item, PathEndMode.Touch, Danger.Deadly)} " +
                $"reach-storage={pawn.CanReach(destination, PathEndMode.OnCell, Danger.Deadly)}");
            return null;
        }
        job.workGiverDef = giver.def;
        return () => pawn.jobs.TryTakeOrderedJobPrioritizedWork(job, giver, item.Position);
    }

    internal string ReadOrder()
    {
        var job = pawn.CurJob;
        if (job?.def != haul || !job.playerForced || job.workGiverDef != giver.def)
            return "missing-forced-inventory-job";
        if ((job.targetA.Thing != item && job.targetQueueA?.Any(target => target.Thing == item) != true) ||
            job.targetB.Cell != destination)
            return "wrong-haul-job-targets";
        if (!map.reservationManager.ReservedBy(item, pawn, job) ||
            !map.reservationManager.ReservedBy(destination, pawn, job))
            return "missing-haul-reservations";
        return "started";
    }

    internal string OrderEvidence() =>
        FormattableString.Invariant($"pawn={pawn.thingIDNumber}:job={pawn.CurJob.loadID}:storage={destination.x},{destination.z}");

    internal (string Status, string Evidence) Sample(int elapsed, bool timedOut)
    {
        bool inInventory = pawn.inventory.innerContainer.Contains(item);
        bool stored = item.Spawned && item.Map == map && item.Position == destination;
        var job = pawn.CurJob;
        fled |= job?.def.defName is "FleeAndCower" or "Flee";
        bool working = job?.def == haul || job?.def.defName == "UnloadYourHauledInventory";
        string result = progress.Observe(elapsed, inInventory, stored, item.Destroyed,
            pawn.Downed || pawn.Dead, working, timedOut);
        if (result == null)
            return timedOut ? ("SKIP", "haul-live-ticks-stalled") : (null, null);

        var time = map.AsyncTime();
        string status = result == "delivered" ? "PASS" : result == "hauler-incapacitated" ? "SKIP" : "FAIL";
        var target = job?.targetB.Cell ?? IntVec3.Invalid;
        string blocker = "";
        if (result is "unload-timeout" or "pickup-timeout")
        {
            var slotGroup = map.haulDestinationManager.SlotGroupAt(destination);
            var zone = map.zoneManager.ZoneAt(destination);
            bool storageValid = zone is Zone_Stockpile { label: StockpileLabel } && slotGroup?.Settings.AllowedToAccept(item) == true;
            result = HskHaulProgress.DiagnoseTimeout(result, storageValid, item.Spawned && !stored, fled);
            blocker = FormattableString.Invariant(
                $"|health={pawn.health.summaryHealth.SummaryHealthPercent:F3}|rest={pawn.needs?.rest?.CurLevel:F3}|mental={pawn.MentalStateDef?.defName ?? "none"}|drafted={pawn.Drafted}|can-reach={pawn.CanReach(destination, PathEndMode.OnCell, Danger.Deadly)}|can-reserve={pawn.CanReserve(destination)}|storage-valid={storageValid}|zone={zone?.GetType().Name ?? "none"}/{zone?.ID}|slot-group={slotGroup != null}|cargo-spawned={item.Spawned}|cargo-map={item.MapHeld?.uniqueID}|cargo-cell={item.PositionHeld}");
        }
        return (status, FormattableString.Invariant(
            $"{result}|pawn={pawn.thingIDNumber}|thing={ThingId}|pickup={progress.InventoryTick}|in-inventory={inInventory}|job={job?.def.defName ?? "none"}|toil={pawn.jobs.curDriver?.CurToilIndex}|destination={destination.x},{destination.z}|job-target={target.x},{target.z}|map-tick={time.mapTicks}|rng={time.randState:X16}|ids={Find.UniqueIDsManager.nextThingID},{Find.UniqueIDsManager.nextJobID}{blocker}"));
    }
}
