using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> MapActionCases()
        {
            yield return ("mp-meditation-spot-ownership", run => run.MapAssignment<CompAssignableToPawn_MeditationSpot>("meditation-spot"));
            yield return ("mp-throne-ownership", run => run.MapAssignment<CompAssignableToPawn_Throne>("throne"));
            yield return ("mp-deathrest-casket-ownership", run => run.MapAssignment<CompAssignableToPawn_DeathrestCasket>("deathrest-casket"));
            yield return ("mp-grave-ownership", run => run.MapAssignment<CompAssignableToPawn_Grave>("grave"));
            yield return ("mp-quarry-worker-assignment", run => run.MapAssignment<CompAssignableToPawn>("quarry"));
            yield return ("mp-trade-beacon-stockpile", run => run.TradeBeaconStockpile());
            bool skLamp = DefDatabase<ThingDef>.GetNamedSilentFail("SunLamp")?.thingClass?.FullName == "SK.Building_SunLamp";
            yield return ("mp-sun-lamp-growing-zone", run => run.SunLampGrowingZone(skLamp ? "stock-sun-lamp" : "sun-lamp"));
            if (skLamp)
                yield return ("hsk-sun-lamp-growing-zone", run => run.SunLampGrowingZone("sun-lamp"));
            yield return ("mp-gear-drop", run => run.GearDrop());
            yield return ("mp-gear-ingest", run => run.GearIngest());
            yield return ("mp-apparel-forced-reset", run => run.ForcedApparelReset());

            foreach (var scenario in AnimalActionCases())
                yield return scenario;
            foreach (var scenario in StaticCastCases())
                yield return scenario;
        }

        private Thing ActionFixture(string key) => OrderFixture("mp-action-" + key);
        private Pawn ActionColonist => ActionFixture("colonist") is Pawn { Spawned: true, Dead: false } pawn ? pawn : null;

        private IEnumerable<Thing> ActiveMapActionFixtures() => fixtures.ExtraFixtures
            .Where(pair => pair.Key.StartsWith("mp-action-", StringComparison.Ordinal) && !pair.Value.Destroyed)
            .Select(pair => pair.Value);

        private Prepared MapAssignment<T>(string key) where T : CompAssignableToPawn
        {
            if (ActionFixture(key) is not Building { Spawned: true } building ||
                building.GetComp<T>() is not { HasFreeSlot: true } assignment)
                return Prepared.Skip("no-free-assignment-fixture:" + key);
            var pawn = assignment.AssigningCandidates.Where(candidate => (candidate == ActionColonist ||
                    fixtures.ExtraIds.Contains(candidate.thingIDNumber)) && candidate.Map == map && candidate.Spawned &&
                    !assignment.AssignedAnything(candidate) && assignment.CanAssignTo(candidate).Accepted)
                .OrderByDescending(candidate => candidate == ActionColonist).ThenBy(candidate => candidate.thingIDNumber).FirstOrDefault();
            if (pawn == null) return Prepared.Skip("no-eligible-owner-fixture:" + key);
            var assign = Command(typeof(T), nameof(CompAssignableToPawn.TryAssignPawn));
            var remove = Command(typeof(T), nameof(CompAssignableToPawn.TryUnassignPawn));
            bool Listed() => assignment.AssignedPawnsForReading.Contains(pawn);
            colonyCleanup.Add((Listed, () => assignment.TryUnassignPawn(pawn)));
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, assignment, assign, () => new object[] { pawn },
                    () => (Listed() && assignment.AssignedAnything(pawn)).ToString(), "True"),
                AssignmentRemovalStep(assignment, pawn, remove,
                    () => (!Listed() && !assignment.AssignedAnything(pawn)).ToString(), "True"),
            }), building.thingIDNumber);
        }

        private Step AssignmentRemovalStep(CompAssignableToPawn assignment, Pawn pawn, System.Reflection.MethodInfo method,
            Func<string> read, string expected)
        {
            var handler = Sync.handlers.OfType<SyncMethod>().Single(entry => entry.method.Equals(method));
            return new Step(players[0], assignment, method, () => () =>
            {
                if (!handler.DoSync(assignment, pawn, true, false))
                    throw new InvalidOperationException($"Could not send unassignment for pawn {pawn.thingIDNumber} from building {assignment.parent.thingIDNumber}.");
            }, read, expected);
        }

        private Prepared TradeBeaconStockpile() => ActionFixture("trade-beacon") is Building_OrbitalTradeBeacon beacon
            ? MatchingZone<Zone_Stockpile>(beacon, "MakeMatchingStockpile", beacon.TradeableCells,
                DesignatorUtility.FindAllowedDesignator<Designator_ZoneAddStockpile_Resources>())
            : Prepared.Skip("no-trade-beacon-fixture");

        private Prepared SunLampGrowingZone(string key)
        {
            if (ActionFixture(key) is not Building lamp) return Prepared.Skip("no-sun-lamp-site:" + key);
            var cells = lamp is Building_SunLamp vanilla ? vanilla.GrowableCells :
                HarmonyLib.AccessTools.Property(lamp.GetType(), "GrowableCells")?.GetValue(lamp) as IEnumerable<IntVec3>;
            return cells == null ? Prepared.Skip("no-sun-lamp-growing-area:" + lamp.GetType().FullName) :
                MatchingZone<Zone_Growing>(lamp, "MakeMatchingGrowZone", cells,
                    DesignatorUtility.FindAllowedDesignator<Designator_ZoneAdd_Growing>());
        }

        private Prepared MatchingZone<T>(Building building, string method, IEnumerable<IntVec3> area, Designator designator) where T : Zone
        {
            if (designator == null) return Prepared.Skip("matching-zone-designator-unavailable");
            var cells = area.Where(cell => cell.InBounds(map)).ToArray();
            // The designator filters incompatible zones itself. A compatible one could be expanded.
            if (!HskReplayCompatibility.TryGetNewZoneCells(cells, cell => designator.CanDesignateCell(cell).Accepted,
                cell => map.zoneManager.ZoneAt(cell) != null, out var expected))
                return Prepared.Skip("matching-zone-would-edit-an-existing-zone");
            if (expected.Count == 0) return Prepared.Skip("no-matching-zone-cells");
            var original = map.zoneManager.AllZones.ToHashSet();
            IEnumerable<Zone> Added() => map.zoneManager.AllZones.Where(zone => !original.Contains(zone));
            colonyCleanup.Add((() => Added().Any(), () =>
            {
                foreach (var zone in Added().ToArray()) zone.Delete();
            }));
            var open = Command(building.GetType(), method);
            var remove = Command(typeof(Zone), nameof(Zone.Delete));
            var steps = new Queue<Step>();
            Zone[] created = null;
            steps.Enqueue(new Step(players[1], building, open, () =>
                building.GetGizmos().OfType<Command_Action>()
                    .SingleOrDefault(button => !button.Disabled && button.action?.Method == open)?.action, () =>
                {
                    created = Added().OrderBy(zone => zone.ID).ToArray();
                    if (created.Length == 0 || created.Any(zone => zone is not T) ||
                        !HskReplayCompatibility.ZonesMatchCells(expected, created.Select(zone => zone.Cells))) return "False";

                    for (int index = 0; index < created.Length; index++)
                    {
                        var zone = created[index];
                        int remaining = created.Length - index - 1;
                        steps.Enqueue(SessionEdit(0, remove, () => zone,
                            () => (!map.zoneManager.AllZones.Contains(zone) && original.IsSubsetOf(map.zoneManager.AllZones) &&
                                   Added().Count() == remaining).ToString(), "True"));
                    }
                    return "True";
                }, "True", Details: () => "zones=" + string.Join(",", created.Select(zone => $"{zone.ID}/{zone.Cells.Count}"))));
            return new Prepared(steps, building.thingIDNumber);
        }

        private Prepared GearDrop()
        {
            if (ActionColonist is not { } pawn || ActionFixture("drop") is not { } item ||
                pawn.inventory?.innerContainer.Contains(item) != true)
                return Prepared.Skip("no-gear-drop-fixture");
            var tab = new ITab_Pawn_Gear();
            var drop = Command(typeof(ITab_Pawn_Gear), "InterfaceDrop");
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[1], null, drop, () => () =>
                    UsingSelection(pawn, () => drop.Invoke(tab, new object[] { item })),
                    () => (item.Spawned && item.Map == map && item.Position.InHorDistOf(pawn.Position, 1.5f) &&
                        !pawn.inventory.innerContainer.Contains(item)).ToString(), "True",
                    TargetMatches: target => target is ITab_Pawn_Gear),
            }), item.thingIDNumber);
        }

        private Prepared GearIngest()
        {
            if (ActionColonist is not { } pawn || ActionFixture("meal") is not { } meal ||
                pawn.inventory?.innerContainer.Contains(meal) != true || !FoodUtility.WillIngestFromInventoryNow(pawn, meal))
                return Prepared.Skip("no-edible-inventory-fixture");
            var ingest = Command(typeof(FoodUtility), nameof(FoodUtility.IngestFromInventoryNow));
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[0], null, ingest, () => () =>
                    UsingSelection(pawn, () => ingest.Invoke(null, new object[] { pawn, meal })),
                    () => (pawn.CurJob is { } job && job.def == JobDefOf.Ingest && job.targetA.Thing == meal && job.count > 0).ToString(),
                    "True"),
            }), pawn.thingIDNumber);
        }

        private Prepared ForcedApparelReset()
        {
            if (ActionColonist is not { } pawn || ActionFixture("forced-apparel") is not Apparel apparel ||
                pawn.outfits?.forcedHandler is not { } forced || !forced.IsForced(apparel))
                return Prepared.Skip("no-forced-apparel-fixture");
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, forced, Command(typeof(OutfitForcedHandler), nameof(OutfitForcedHandler.Reset)),
                    () => Array.Empty<object>(), () => (!forced.IsForced(apparel) && pawn.apparel.WornApparel.Contains(apparel)).ToString(), "True"),
            }), pawn.thingIDNumber);
        }

        private static void UsingSelection(object target, Action action) => UsingSelection(new[] { target }, action);

        private static void UsingSelection(IReadOnlyList<object> targets, Action action)
        {
            var selector = Find.Selector;
            var previous = selector.SelectedObjects.ToArray();
            selector.ClearSelection();
            try
            {
                foreach (object target in targets)
                    selector.Select(target, false, false);
                action();
            }
            finally
            {
                selector.ClearSelection();
                foreach (object selected in previous)
                    selector.Select(selected, false, false);
            }
        }
    }
}
