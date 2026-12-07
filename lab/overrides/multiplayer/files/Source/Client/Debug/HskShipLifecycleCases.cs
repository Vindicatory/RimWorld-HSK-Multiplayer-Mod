using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskFullQuicktest
{
    internal static bool OwnsShipCountdown(Building root) => fixtures?.ExtraFixtures.TryGetValue(
        $"mp-device-ship-lifecycle-{root.thingIDNumber}", out var testRoot) == true && root == testRoot;
}

internal static partial class HskCommandFixtures
{
    private static void PrepareShipLifecycleFixtures(HskFullGameplay game, Map map, HskFixtureFootprint<IntVec3> footprint,
        List<Thing> created)
    {
        if (map.Parent.GetComponent<EscapeShipComp>() != null || ShipUtility.RequiredParts().Keys.Any(def => def?.building?.shipPart != true))
            return;
        var parts = new List<(ThingDef Def, IntVec3 Offset)>();
        int nextX = 0;
        foreach (var pair in ShipUtility.RequiredParts().OrderBy(pair => pair.Key.defName, StringComparer.Ordinal))
        {
            var rect = GenAdj.OccupiedRect(IntVec3.Zero, Rot4.North, pair.Key.Size);
            for (int i = 0; i < pair.Value; i++)
            {
                parts.Add((pair.Key, new IntVec3(nextX - rect.minX, 0, 0)));
                nextX += rect.Width;
            }
        }
        IEnumerable<IntVec3> Site(IntVec3 origin) => parts.SelectMany(part =>
            GenAdj.OccupiedRect(origin + part.Offset, Rot4.North, part.Def.Size).ExpandedBy(1).Cells).Distinct();
        var site = CandidateCells(map).FirstOrFallback(origin =>
        {
            var cells = Site(origin).ToArray();
            return cells.All(cell => cell.InBounds(map) && cell.GetEdifice(map) == null && !cell.Roofed(map)) && footprint.TryReserve(cells);
        }, IntVec3.Invalid);
        if (!site.IsValid) return;

        foreach (var part in parts)
        {
            var building = SpawnBuilding(map, part.Def, site + part.Offset, Faction.OfPlayer, created);
            Keep(building);
            if (building is not Building_CryptosleepCasket casket) continue;
            var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false, allowFood: false, dontGiveWeapon: true));
            created.Add(pawn);
            Keep(pawn);
            if (!casket.GetDirectlyHeldThings().TryAdd(pawn, canMergeWithExistingStacks: false))
                throw new InvalidOperationException("The test ship could not load its passenger.");
        }

        void Keep(Thing thing)
        {
            game.ExtraIds.Add(thing.thingIDNumber);
            game.ExtraFixtures.Add($"mp-device-ship-lifecycle-{thing.thingIDNumber}", thing);
        }
    }
}

internal static partial class HskCommandScenarios
{
    private static IEnumerable<Thing> ShipLifecycleFixtures(HskFullGameplay fixtures) => fixtures.ExtraFixtures
        .Where(pair => pair.Key.StartsWith("mp-device-ship-lifecycle-", StringComparison.Ordinal)).Select(pair => pair.Value);

    [HarmonyPatch(typeof(ShipCountdown), nameof(ShipCountdown.ShipCountdownUpdate))]
    private static class HoldTestShipCountdown
    {
        private static bool Prefix()
        {
            if (!ShipCountdown.CountingDown || ShipCountdown.shipRoot is not { } root || !HskFullQuicktest.OwnsShipCountdown(root))
                return true;
            if (!HskFullQuicktest.Active) ShipCountdown.CancelCountdown();
            return false;
        }
    }

    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void SetTestShipReady(bool ready)
    {
        if (!Multiplayer.ExecutingCmds || !HskFullQuicktest.Active || ActiveFixtures is not { } fixtures) return;
        var parts = ShipLifecycleFixtures(fixtures).OfType<Building>().Where(part => part.Spawned).ToArray();
        if (ready)
        {
            foreach (var comp in parts.Select(part => part.TryGetComp<CompHibernatable>()).OfType<CompHibernatable>())
            {
                comp.State = HibernatableStateDefOf.Running;
                comp.endStartupTick = 0;
            }
        }
        else if (ShipCountdown.shipRoot != null && parts.Contains(ShipCountdown.shipRoot))
            ShipCountdown.CancelCountdown();
    }

    internal static void CancelTestShipCountdown(HskFullGameplay fixtures)
    {
        if (ShipCountdown.CountingDown && ShipCountdown.shipRoot is { } root &&
            fixtures.ExtraFixtures.ContainsKey($"mp-device-ship-lifecycle-{root.thingIDNumber}")) ShipCountdown.CancelCountdown();
    }

    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> ShipLifecycleCases()
        {
            yield return ("mp-ship-start-reactor", run => run.StartShipReactor());
            yield return ("mp-ship-launch-countdown", run => run.StartShipCountdown());
        }

        private Building_ShipComputerCore TestShipCore => ShipLifecycleFixtures(fixtures).OfType<Building_ShipComputerCore>()
            .SingleOrDefault(core => core.Spawned);

        private Prepared StartShipReactor()
        {
            var core = TestShipCore;
            if (core == null) return Prepared.Skip("no-test-ship");
            var expectedParts = ShipLifecycleFixtures(fixtures).OfType<Building>().ToHashSet();
            var sleepers = expectedParts.Select(part => part.TryGetComp<CompHibernatable>()).OfType<CompHibernatable>().ToArray();
            if (!expectedParts.SetEquals(ShipUtility.ShipBuildingsAttachedTo(core)) || sleepers.Length == 0 ||
                sleepers.Any(comp => comp.State != HibernatableStateDefOf.Hibernating))
                return Prepared.Skip("no-isolated-ship-with-hibernating-reactor");
            var entry = Command(typeof(ShipUtility), nameof(ShipUtility.StartupHibernatingParts));
            return SingleDeviceStep(core, InvokeStep(1, null, entry, () => new object[] { core }, () =>
                sleepers.All(comp => comp.State == HibernatableStateDefOf.Starting && comp.endStartupTick > Find.TickManager.TicksGame)
                    .ToString(), "True"));
        }

        private Prepared StartShipCountdown()
        {
            var core = TestShipCore;
            if (core == null || ShipCountdown.CountingDown) return Prepared.Skip("no-test-ship-or-existing-countdown");
            var parts = ShipLifecycleFixtures(fixtures).OfType<Building>().ToHashSet();
            if (!parts.SetEquals(ShipUtility.ShipBuildingsAttachedTo(core))) return Prepared.Skip("ship-parts-not-connected");
            var setup = Command(typeof(HskCommandScenarios), nameof(SetTestShipReady));
            var launch = Command(typeof(Building_ShipComputerCore), "TryLaunch");
            colonyCleanup.Add((() => ShipCountdown.CountingDown && ShipCountdown.shipRoot == core, ShipCountdown.CancelCountdown));
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(0, null, setup, () => new object[] { true }, () => (!ShipUtility.LaunchFailReasons(core).Any()).ToString(), "True")
                    with { Details = () => string.Join(",", ShipUtility.LaunchFailReasons(core)) },
                DeviceGizmo(1, core, core, launch.Name, core.GetGizmos,
                    () => (ShipCountdown.CountingDown && ShipCountdown.shipRoot == core && parts.All(part => part.Spawned)).ToString(), "True"),
                InvokeStep(0, null, setup, () => new object[] { false },
                    () => (!ShipCountdown.CountingDown && parts.All(part => part.Spawned)).ToString(), "True"),
            }), core.thingIDNumber);
        }
    }
}
