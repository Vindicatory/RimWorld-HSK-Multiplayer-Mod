using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Multiplayer.Client.Patches;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private Thing OrderFixture(string key) => fixtures.ExtraFixtures.GetValueOrDefault(key);
        private IEnumerable<Thing> ActiveCeOrderFixtures() => fixtures.ExtraFixtures
            .Where(pair => !pair.Value.Destroyed && (pair.Key.StartsWith("ce-orders-", StringComparison.Ordinal) ||
                pair.Key.StartsWith("ce-order-", StringComparison.Ordinal) || pair.Key.StartsWith("ce-pickup-", StringComparison.Ordinal) ||
                pair.Key is "ce-loadout-worker" or "ce-loadout-request"))
            .Select(pair => pair.Value);
        private Pawn OrderWorker => OrderFixture("ce-orders-worker") as Pawn;
        private static Type CeOrders => Ce("HarmonyCE.FloatMenuMakerMap_Modify_AddHumanlikeOrders");

        private static string ReadJob(Pawn pawn) => pawn.CurJob is { } job
            ? JobState(job.def, job.targetA.Thing, job.targetB.Thing, job.count)
            : "no-job";

        private static string JobState(JobDef def, Thing first, Thing second, int count) =>
            FormattableString.Invariant($"{def.defName}/{first?.thingIDNumber}/{second?.thingIDNumber}/{count}");

        private Prepared PrepareCeClearTarget()
        {
            var turret = fixtures.Turret;
            var type = turretType;
            var attack = Command(type, "OrderAttack");
            var cancel = Command(type, "SyncedResetForcedTarget");
            var verb = ((CompEquippable)Property(turret, "GunCompEq")).PrimaryVerb;
            var arc = Property(turret, "CompFireArc");
            var withinArc = arc == null ? null : AccessTools.Method(arc.GetType(), "WithinFireArc", new[] { typeof(LocalTargetInfo) });
            var origin = turret.Position;
            var target = GenRadial.RadialCellsAround(origin, Math.Min(verb.verbProps.range, 10f), false)
                .FirstOrFallback(cell => cell.InBounds(map) && cell.Standable(map) && !cell.Fogged(map) &&
                    (cell - origin).LengthHorizontal >= Math.Max(2f, verb.verbProps.minRange) &&
                    (withinArc == null || (bool)withinArc.Invoke(arc, new object[] { new LocalTargetInfo(cell) })), IntVec3.Invalid);
            if (!target.IsValid || !((bool)Property(turret, "PlayerControlled")))
                return Prepared.Skip("no-player-controlled-turret-target");
            string State(LocalTargetInfo info) => info.IsValid ? $"{info.Cell.x},{info.Cell.z}" : "clear";
            string Read() => State((LocalTargetInfo)Field(turret, "forcedTarget"));
            Action Stop() => turret.GetGizmos().OfType<Command_Action>()
                .FirstOrDefault(g => !g.Disabled && g.defaultLabel == "CommandStopForceAttack".Translate().ToString())?.action;
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, turret, attack, () => new object[] { new LocalTargetInfo(target) }, Read, State(target)),
                new Step(players[0], turret, cancel, Stop, Read, "clear"),
            }), turret.thingIDNumber);
        }

        private Prepared PrepareCePickups()
        {
            var pawn = OrderWorker;
            var one = OrderFixture("ce-pickup-single");
            var all = OrderFixture("ce-pickup-all");
            var some = OrderFixture("ce-pickup-count");
            if (pawn == null || one == null || all == null || some == null)
                return Prepared.Skip("no-pickup-fixture");
            var manager = Ce("LoadoutManager");
            var records = AccessTools.DeclaredMethod(manager, "GetHoldRecords");
            string Held()
            {
                var list = (IList)records.Invoke(null, new object[] { pawn });
                return list == null ? "" : string.Join(",", list.Cast<object>()
                    .OrderBy(r => ((ThingDef)Property(r, "thingDef")).defName, StringComparer.Ordinal)
                    .Select(r => $"{((ThingDef)Property(r, "thingDef")).defName}*{Field(r, "count")}"));
            }
            string State(Thing thing) => $"{ReadJob(pawn)}|{thing.IsForbidden(pawn)}|{Held()}";
            string Record(Thing thing, int count) => $"{thing.def.defName}*{count}";
            string r1 = Record(one, 1);
            string r2 = Record(all, all.stackCount);
            string r3 = Record(some, 2);
            string Ordered(params string[] entries) => string.Join(",", entries.OrderBy(e => e, StringComparer.Ordinal));
            Step Pickup(int actor, string name, Thing thing, int count, string expected, params object[] extra) =>
                InvokeStep(actor, null, Command(CeOrders, name),
                    () => new object[] { pawn, thing }.Concat(extra).ToArray(), () => State(thing),
                    $"{JobState(JobDefOf.TakeInventory, thing, null, count)}|False|{expected}");
            return new Prepared(new Queue<Step>(new[]
            {
                Pickup(1, "Pickup", one, 1, r1),
                Pickup(0, "PickupAll", all, all.stackCount, Ordered(r1, r2)),
                Pickup(1, "PickupCount", some, 2, Ordered(r1, r2, r3), 2),
                InvokeStep(0, null, Command(Ce("ITab_Inventory"), "SyncedHoldTrackerForget"),
                    () => new object[] { pawn, all }, Held, Ordered(r1, r3)),
                InvokeStep(1, null, Command(Ce("PawnColumnWorker_Loadout"), "HoldTrackerClear"),
                    () => new object[] { pawn }, Held, ""),
            }), pawn.thingIDNumber);
        }

        private Prepared PrepareLoadoutFromGear()
        {
            var pawn = OrderWorker;
            if (pawn?.equipment.Primary is not { } weapon) return Prepared.Skip("no-armed-loadout-fixture");
            var tab = Ce("ITab_Inventory");
            var dialog = Ce("Dialog_ManageLoadouts");
            var manager = Ce("LoadoutManager");
            var loadouts = (IList)AccessTools.Property(manager, "Loadouts").GetValue(null);
            var assigned = (IDictionary)AccessTools.Property(manager, "AssignedLoadouts").GetValue(null);
            object Assigned()
            {
                var extended = AccessTools.TypeByName("CombatExtended.ExtendedLoadout.LoadoutMulti_Manager");
                var multi = extended == null ? null : ((IDictionary)AccessTools.Field(extended, "assignedLoadoutsMulti").GetValue(null))[pawn];
                if (multi != null && ((IList)Property(multi, "Loadouts"))[0] is { } first &&
                    first != AccessTools.Property(manager, "DefaultLoadout").GetValue(null))
                    return first;
                return assigned[pawn] ?? AccessTools.Property(manager, "DefaultLoadout").GetValue(null);
            }
            int count = loadouts.Count;
            int nextId = loadouts.Cast<object>().Select(l => (int)Field(l, "uniqueID")).DefaultIfEmpty(0).Max() + 1;
            string Read()
            {
                if (Assigned() is not { } entry || !loadouts.Contains(entry)) return "no-assigned-loadout";
                var slots = ((IList)Property(entry, "OwnSlots")).Cast<object>();
                var weaponSlot = slots.Where(s => ReferenceEquals(Field(s, "_def"), weapon.def)).Select(s => (int)Property(s, "count"));
                return $"{Field(entry, "uniqueID")}/{loadouts.Count}/{string.Join(",", weaponSlot)}";
            }
            var generate = InvokeStep(1, null, Command(tab, "SyncedAddLoadout"), () => new object[] { pawn },
                Read, $"{nextId}/{count + 1}/1") with
            {
                Details = () =>
                {
                    if (Multiplayer.session.playerId == players[1])
                        Find.WindowStack.Windows.FirstOrDefault(dialog.IsInstanceOfType)?.Close(false);
                    return $"generated-for={pawn.thingIDNumber}";
                },
            };
            var remove = InvokeStep(0, null, Command(dialog, "RemoveLoadout"), () => new[] { Assigned() },
                () => $"{loadouts.Count}/{ReferenceEquals(Assigned(), AccessTools.Property(manager, "DefaultLoadout").GetValue(null))}",
                $"{count}/True");
            return new Prepared(new Queue<Step>(new[] { generate, remove }), pawn.thingIDNumber);
        }

        private Prepared PrepareCeUpdateLoadout()
        {
            var pawn = OrderFixture("ce-loadout-worker") as Pawn;
            var stack = OrderFixture("ce-loadout-request");
            var extended = AccessTools.TypeByName("CombatExtended.ExtendedLoadout.LoadoutMulti_Manager");
            if (pawn == null || stack == null || extended == null) return Prepared.Skip("no-personal-loadout-fixture");
            var assignments = (IDictionary)AccessTools.Field(extended, "assignedLoadoutsMulti").GetValue(null);
            if (assignments[pawn] is not { } combined || Property(combined, "PersonalLoadout") is not { } personal)
                return Prepared.Skip("no-personal-loadout-for-worker");
            IList Slots() => (IList)Property(personal, "OwnSlots");
            if (Slots().Count != 0) return Prepared.Skip("personal-loadout-already-populated");
            string SlotsState() => string.Join(",", Slots().Cast<object>()
                .Select(slot => $"{((Def)Field(slot, "_def")).defName}*{Property(slot, "count")}"));
            var dialog = Ce("Dialog_ManageLoadouts");
            const int quantity = 2;
            int? previousJob = pawn.CurJob?.loadID;
            string ReadPickup()
            {
                var job = pawn.CurJob;
                var target = job?.targetA.Thing;
                var definition = target?.GetInnerIfMinified()?.def;
                if (job?.def == JobDefOf.TakeCountToInventory && target is { Destroyed: false } && target.MapHeld == map &&
                    !job.targetB.IsValid && HskEquipmentSelection.MatchesPickup(definition, stack.def, job.count, quantity, job.loadID, previousJob))
                    return "ordered";
                return $"{ReadJob(pawn)}:def={definition?.defName ?? "none"}:job-id={job?.loadID}";
            }
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(0, null, Command(dialog, "AddLoadoutSlotSpecific"), () => new object[] { personal, stack.def, quantity },
                    SlotsState, $"{stack.def.defName}*{quantity}"),
                InvokeStep(1, null, Command(Ce("PawnColumnWorker_Loadout"), "UpdateLoadoutNow"), () => new object[] { pawn },
                    ReadPickup, "ordered") with { Details = () => $"pickup={ReadJob(pawn)}:def={stack.def.defName}" },
                InvokeStep(0, null, Command(dialog, "RemoveSlot"), () => new object[] { personal, 0 }, SlotsState, ""),
            }), pawn.thingIDNumber);
        }

        private Prepared PrepareCeInventoryOrders()
        {
            var pawn = OrderWorker;
            var food = OrderFixture("ce-order-food");
            var drop = OrderFixture("ce-order-drop");
            var haul = OrderFixture("ce-order-drop-haul");
            if (pawn == null || food == null || drop == null || haul == null)
                return Prepared.Skip("no-inventory-tab-fixture");
            var type = Ce("ITab_Inventory");
            Step TabStep(int actor, string name, Thing item, Func<string> read, string expected)
            {
                var method = Command(type, name);
                Action Control() => () =>
                {
                    // These tab handlers serialize the map selection and reconstruct the tab on replay.
                    var selector = Find.Selector;
                    var previous = selector.SelectedObjectsListForReading.ToArray();
                    selector.ClearSelection();
                    selector.Select(pawn, false, false);
                    try { method.Invoke(Activator.CreateInstance(type), new object[] { item }); }
                    finally
                    {
                        selector.ClearSelection();
                        foreach (var selected in previous) selector.Select(selected, false, false);
                    }
                };
                return new Step(players[actor], type, method, Control, read, expected);
            }
            string Dropped(Thing thing) =>
                $"{thing.Spawned && thing.Map == map && thing.Position.DistanceToSquared(pawn.Position) <= 4}/{pawn.inventory.innerContainer.Contains(thing)}/{thing.stackCount}";
            int count = Math.Min(food.stackCount, Math.Min(food.def.ingestible.maxNumToIngestAtOnce,
                FoodUtility.WillIngestStackCountOf(pawn, food.def, food.GetStatValue(StatDefOf.Nutrition))));
            return new Prepared(new Queue<Step>(new[]
            {
                TabStep(1, "SyncedInterfaceDrop", drop, () => Dropped(drop), $"True/False/{drop.stackCount}"),
                TabStep(0, "SyncedInterfaceDropHaul", haul, () => Dropped(haul), $"True/False/{haul.stackCount}"),
                TabStep(1, "SyncedInterfaceIngest", food, () => ReadJob(pawn), JobState(JobDefOf.Ingest, food, null, count)),
            }), pawn.thingIDNumber);
        }

        private Prepared PrepareCeReloadApparel()
        {
            var pawn = OrderWorker;
            var apparel = OrderFixture("ce-order-reload-apparel");
            var ammo = OrderFixture("ce-order-reload-ammo");
            if (pawn == null || apparel == null || ammo == null) return Prepared.Skip("no-reloadable-apparel-fixture");
            var order = Command(Ce("ITab_Inventory"), "SyncedReloadApparel");
            int? previousJob = pawn.CurJob?.loadID;
            int previousCarry = CarriedAmmo(pawn, ammo.def);
            string Read() => ObserveApparelReload(pawn, apparel, ammo.def, previousJob, previousCarry) > 0 ? "ordered" : ReadJob(pawn);
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(0, null, order, () => new object[] { pawn, apparel, ammo }, Read, "ordered"),
            }), apparel.thingIDNumber);
        }

        private static int CarriedAmmo(Pawn pawn, ThingDef def) =>
            pawn.carryTracker.CarriedThing is { } carried && carried.def == def ? carried.stackCount : 0;

        private static int ObserveApparelReload(Pawn pawn, Thing apparel, ThingDef ammo, int? previousJob, int previousCarry)
        {
            if (pawn.CurJob is not { } job || job.loadID == previousJob || job.def != JobDefOf.Reload || job.targetA.Thing != apparel)
                return 0;
            bool hasTarget = Patches.HskEquipmentSelection.MatchesReloadTarget(job.targetB.Thing,
                job.targetQueueB?.Select(target => target.Thing), stack => stack.def == ammo && stack.Spawned);
            return Patches.HskEquipmentSelection.ObservedReloadCount(job.count, previousCarry, CarriedAmmo(pawn, ammo), hasTarget);
        }

        private Prepared PrepareCeGiveAmmo()
        {
            var pawn = OrderWorker;
            var recipient = fixtures.Formation[0];
            var ammo = OrderFixture("ce-order-give-ammo");
            var type = Ce("CompAmmoGiver");
            var comp = recipient.AllComps.FirstOrDefault(type.IsInstanceOfType);
            if (pawn == null || ammo == null || comp == null) return Prepared.Skip("no-ammo-transfer-fixture");
            var order = Command(type, "GiveAmmo");
            string Read() => $"{pawn.CurJob?.def.defName}/{pawn.CurJob?.targetA.Thing?.thingIDNumber}/" +
                $"{pawn.CurJob?.targetB.Thing?.thingIDNumber}/{Field(comp, "ammoAmountToGive")}";
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, comp, order, () => new object[] { pawn, ammo, 2 }, Read,
                    $"GiveAmmo/{recipient.thingIDNumber}/{ammo.thingIDNumber}/2"),
            }), recipient.thingIDNumber);
        }

        private Prepared PrepareCeStabilize()
        {
            var doctor = OrderWorker;
            var patient = OrderFixture("ce-orders-patient");
            var industrial = OrderFixture("ce-order-medicine");
            var herbal = OrderFixture("ce-order-herbal");
            if (doctor == null || patient == null || industrial == null || herbal == null)
                return Prepared.Skip("no-stabilization-fixture");
            var job = DefDatabase<JobDef>.GetNamed("Stabilize");
            var stabilize = Command(CeOrders, "Stabilize");
            var assign = Command(CeOrders, "AssignStabilizeJob");
            var strongest = new[] { industrial, herbal }.OrderByDescending(t => t.GetStatValue(StatDefOf.MedicalPotency)).First();
            var other = strongest == industrial ? herbal : industrial;
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, null, stabilize, () => new object[] { doctor, patient }, () => ReadJob(doctor),
                    JobState(job, patient, strongest, 1)),
                InvokeStep(0, null, assign, () => new object[] { doctor, patient, other }, () => ReadJob(doctor),
                    JobState(job, patient, other, 1)),
            }), patient.thingIDNumber);
        }
    }
}
