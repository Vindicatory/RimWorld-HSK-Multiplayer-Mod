using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareAnomalySelectionFixtures(HskFullGameplay game, Map map, HskFixtureFootprint<IntVec3> footprint,
        List<Thing> created)
    {
        if (!ModsConfig.AnomalyActive) return;
        if (DefDatabase<ThingDef>.GetNamedSilentFail("GoldenCube") is { } cubeDef && CandidateCells(map)
            .FirstOrFallback(cell => footprint.TryReserve(new[] { cell }), IntVec3.Invalid) is { IsValid: true } cubeCell)
        {
            var cube = GenSpawn.Spawn(ThingMaker.MakeThing(cubeDef), cubeCell, map);
            Track("cube", cube);
            CompleteStudy(cube);
        }

        if (DefDatabase<ThingDef>.GetNamedSilentFail("HoldingPlatform") is not { } platformDef ||
            !typeof(Building_HoldingPlatform).IsAssignableFrom(platformDef.thingClass) ||
            DefDatabase<PawnKindDef>.GetNamedSilentFail("Nociosphere") is not { } kind ||
            FindBuildingSite(map, footprint, platformDef) is not { Building.IsValid: true } site) return;
        bool hadPlatform = Find.Anomaly.hasBuiltHoldingPlatform;
        try
        {
            if (SpawnBuilding(map, platformDef, site.Building, Faction.OfPlayer) is not Building_HoldingPlatform platform) return;
            Track("platform", platform);
            var sphere = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, Faction.OfEntities, forceGenerateNewPawn: true,
                canGeneratePawnRelations: false, allowFood: false, dontGiveWeapon: true));
            Track("sphere", sphere);
            if (!platform.GetDirectlyHeldThings().TryAdd(sphere, canMergeWithExistingStacks: false))
                throw new InvalidOperationException("The test holding platform could not contain its Nociosphere.");
            CompleteStudy(sphere);
        }
        finally { Find.Anomaly.hasBuiltHoldingPlatform = hadPlatform; }

        static void CompleteStudy(Thing thing)
        {
            if (thing.TryGetComp<CompStudyUnlocks>() is { } study)
                study.nextIndex = study.studyProgress = study.Props.studyNotes.Count;
        }

        void Track(string key, Thing thing)
        {
            created.Add(thing);
            game.ExtraIds.Add(thing.thingIDNumber);
            game.ExtraFixtures.Add("mp-device-anomaly-selection-" + key, thing);
        }
    }
}

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> AnomalySelectionCases()
        {
            yield return ("mp-golden-cube-deactivation-confirmation", run => run.BeginCubeDeactivation());
            yield return ("mp-nociosphere-destination-selection", run => run.OpenNociosphereDestination());
        }

        private Thing AnomalySelectionFixture(string key) => DeviceFixture("anomaly-selection-" + key);

        private Prepared BeginCubeDeactivation()
        {
            if (AnomalySelectionFixture("cube") is not { Spawned: true } cube || cube.TryGetComp<CompGoldenCube>() is not { Deactivatable: true } comp ||
                AdvancedFixture("worker") is not Pawn { Spawned: true, Downed: false } worker ||
                !comp.ValidateTarget(new LocalTargetInfo(worker), showMessages: false)) return Prepared.Skip("no-studied-cube-and-worker");
            var entry = Command(typeof(CompGoldenCube), nameof(ITargetingSource.OrderForceTarget));
            var previous = Find.WindowStack.Windows.ToHashSet();
            bool Read()
            {
                var dialog = Find.WindowStack.Windows.OfType<Dialog_MessageBox>().FirstOrDefault(window =>
                    !previous.Contains(window) && window.buttonAAction?.Method.DeclaringType?.DeclaringType == typeof(CompGoldenCube));
                dialog?.Close(doCloseSound: false);
                return (Multiplayer.session.playerId != players[1] || dialog != null) && cube.Spawned &&
                    !worker.jobs.AllJobs().Any(job => job.targetA.Thing == cube);
            }
            return SingleDeviceStep(cube, InvokeStep(1, comp, entry,
                () => new object[] { new LocalTargetInfo(worker) }, () => Read().ToString(), "True"));
        }

        private Prepared OpenNociosphereDestination()
        {
            if (AnomalySelectionFixture("platform") is not Building_HoldingPlatform { Spawned: true, HeldPawn: { } sphere } platform ||
                sphere.TryGetComp<CompNociosphere>() is not { CanSend: true } comp || AdvancedFixture("worker") is not Pawn { Spawned: true } worker ||
                !comp.ValidateTarget(new LocalTargetInfo(worker), showMessages: false)) return Prepared.Skip("no-ready-contained-nociosphere");
            var entry = Command(typeof(CompNociosphere), nameof(ITargetingSource.OrderForceTarget));
            var originalLocation = comp.sendLocation;
            var previousAction = Find.Targeter.action;
            bool Read()
            {
                var action = Find.Targeter.action;
                bool opened = action != previousAction && action?.Method.DeclaringType?.DeclaringType == typeof(CompNociosphere);
                if (opened) Find.Targeter.StopTargeting();
                return (Multiplayer.session.playerId != players[1] || opened) && platform.HeldPawn == sphere &&
                    comp.sendLocation == originalLocation && !worker.jobs.AllJobs().Any(job => job.targetA.Thing == sphere);
            }
            return SingleDeviceStep(platform, InvokeStep(1, comp, entry,
                () => new object[] { new LocalTargetInfo(worker) }, () => Read().ToString(), "True"));
        }
    }
}
