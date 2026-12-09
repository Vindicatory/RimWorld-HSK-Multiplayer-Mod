using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareColonyControlFixtures(HskFullGameplay game, Map map, HskFixtureFootprint<IntVec3> footprint,
        List<Thing> created)
    {
        var lamp = DefDatabase<ThingDef>.GetNamedSilentFail("StandingLamp");
        if (lamp != null)
        {
            AddBuilding("lamp-a", lamp);
            AddBuilding("lamp-b", lamp);
            AddBuilding("lamp-control", lamp);
            if (lamp.Size == IntVec2.One && lamp.GetCompProperties<CompProperties_Power>()?.compClass == typeof(CompPowerTrader) &&
                DefDatabase<ThingDef>.GetNamedSilentFail("PowerConduit") is { Size: var conduitSize } conduit && conduitSize == IntVec2.One)
            {
                var offset = IntVec3.East * 3;
                var origin = CandidateCells(map).FirstOrFallback(cell =>
                    GenRadial.RadialCellsAround(cell, 9f, true).Where(near => near.InBounds(map))
                        .All(near => near.GetThingList(map).All(thing => thing.TryGetComp<CompPower>() == null)) &&
                    footprint.TryReserve(new[] { cell - offset, cell, cell + offset }), IntVec3.Invalid);
                if (origin.IsValid)
                {
                    Spawn("wire-a", conduit, origin - offset);
                    Spawn("wire-b", conduit, origin + offset);
                    Spawn("reconnect", lamp, origin);
                    map.powerNetManager.UpdatePowerNetsAndConnections_First();
                }
            }
        }

        if (ModsConfig.AnomalyActive && AddBuilding("heater", DefDatabase<ThingDef>.GetNamedSilentFail("AtmosphericHeater"))
                ?.GetComp<Comp_AtmosphericHeater>() is { } heater)
            heater.TargetTemperature = 36f;
        var fuel = DefDatabase<ThingDef>.AllDefsListForReading.Where(def => def.BuildableByPlayer &&
            typeof(Building).IsAssignableFrom(def.thingClass) && def.GetCompProperties<CompProperties_Refuelable>()
                is { targetFuelLevelConfigurable: true, fuelIsMortarBarrel: false, fuelCapacity: >= 2f })
            .OrderBy(def => def.defName == "PodLauncher" ? 0 : 1).ThenBy(def => def.defName, StringComparer.Ordinal).FirstOrDefault();
        if (fuel != null)
        {
            AddBuilding("fuel-a", fuel);
            AddBuilding("fuel-b", fuel);
            AddBuilding("fuel-control", fuel);
        }
        var scanner = DefDatabase<ThingDef>.GetNamedSilentFail("LongRangeMineralScanner");
        AddBuilding("scanner-a", scanner);
        AddBuilding("scanner-b", scanner);
        AddBuilding("scanner-control", scanner);

        if (AddBuilding("wind", DefDatabase<ThingDef>.GetNamedSilentFail("WindTurbine"))?.GetComp<CompAutoCutWindTurbine>() is { } cutter)
        {
            var cutPlant = cutter.AutoCutFilter.AllowedThingDefs.Where(def => def.plant is { allowAutoCut: true })
                .OrderBy(def => def.defName, StringComparer.Ordinal).FirstOrDefault();
            if (cutPlant != null)
                AddPlant("wind-plant", cutPlant, cutter.GetAutoCutCells().Where(cell => cell.InBounds(map) &&
                    map.zoneManager.ZoneAt(cell) == null && cell.GetThingList(map).Count == 0));
        }
        var cropDef = DefDatabase<ThingDef>.GetNamedSilentFail("Plant_Potato");
        foreach (string key in new[] { "blighted-a", "blighted-b", "healthy" })
            if (cropDef != null && AddPlant(key, cropDef, CandidateCells(map)) is { } plant && key != "healthy")
            {
                plant.CropBlighted();
                if (plant.Blight is { } blight) Keep(key + "-filth", blight);
            }

        if (DefDatabase<WorkGiverDef>.GetNamedSilentFail("HaulGeneral") is { } haul && AddColonist("priority-worker") is { } worker)
        {
            var wait = JobMaker.MakeJob(JobDefOf.Wait);
            wait.expiryInterval = 500;
            wait.playerForced = true;
            worker.jobs.StartJob(wait);
            worker.mindState.priorityWork.Set(worker.Position, haul);
        }
        if (ModsConfig.BiotechActive && Reserve(CandidateCells(map)) is { IsValid: true } infantCell)
        {
            var infant = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false, allowFood: false, dontGiveWeapon: true,
                fixedBiologicalAge: 0f, fixedChronologicalAge: 0f, developmentalStages: DevelopmentalStage.Newborn));
            Keep("infant", infant);
            GenSpawn.Spawn(infant, infantCell, map);
        }
        if (ModsConfig.IdeologyActive && DefDatabase<ThingDef>.GetNamedSilentFail("BiosculpterPod") is { } podDef &&
            AddBuilding("pod", podDef)?.GetComp<CompBiosculpterPod>() is { } pod && AddColonist("pod-occupant") is { } occupant &&
            pod.AvailableCycles.OfType<CompBiosculpterPod_HealingCycle>().FirstOrDefault() is { } cycle)
        {
            if (pod.parent.TryGetComp<CompPowerTrader>() is { } power) power.PowerOn = true;
            pod.liquifiedNutrition += pod.RequiredNutritionRemaining;
            pod.TryAcceptPawn(occupant, cycle);
        }

        if (DefDatabase<ThingDef>.GetNamedSilentFail("Chemfuel") is { } fuelItem &&
            fuelItem.GetCompProperties<CompProperties_Explosive>() is { explodeOnDestroyed: false } &&
            Reserve(CandidateCells(map)) is { IsValid: true } fuelCell)
        {
            var stack = ThingMaker.MakeThing(fuelItem);
            Keep("wick", stack);
            GenSpawn.Spawn(stack, fuelCell, map);
        }

        var turret = DefDatabase<ThingDef>.AllDefsListForReading.Where(def => def.thingClass == typeof(Building_TurretGun) &&
            def.CanHaveFaction && def.building?.turretGunDef != null && def.HasComp(typeof(CompMannable)))
            .OrderBy(def => def.defName.StartsWith("HSKLabNative_", StringComparison.Ordinal)).ThenBy(def => def.defName, StringComparer.Ordinal).FirstOrDefault();
        AddBuilding("turret", turret);
        var shellDef = DefDatabase<ThingDef>.GetNamedSilentFail("HSKLabNative_Shell_HighExplosive") ??
            DefDatabase<ThingDef>.AllDefsListForReading.Where(def => def.projectileWhenLoaded != null)
                .OrderBy(def => def.defName, StringComparer.Ordinal).FirstOrDefault();
        if (shellDef != null)
        {
            var mortar = DefDatabase<ThingDef>.AllDefsListForReading.Where(def => def.thingClass == typeof(Building_TurretGun) &&
                def.CanHaveFaction && def.building?.turretGunDef?.HasComp(typeof(CompChangeableProjectile)) == true)
                .OrderBy(def => def.defName == "Turret_Mortar" ? 0 : 1).ThenBy(def => def.defName, StringComparer.Ordinal).FirstOrDefault();
            if (AddBuilding("mortar", mortar) is Building_TurretGun loaded && loaded.gun.TryGetComp<CompChangeableProjectile>() is { } shell)
                shell.LoadShell(shellDef, 1);
        }

        IntVec3 Reserve(IEnumerable<IntVec3> cells) => cells.FirstOrFallback(cell => footprint.TryReserve(new[] { cell }), IntVec3.Invalid);

        Pawn AddColonist(string key)
        {
            var cell = Reserve(CandidateCells(map));
            if (!cell.IsValid) return null;
            var pawn = SpawnPawn(map, cell, candidate => candidate.DevelopmentalStage.Adult(), created);
            Track(key, pawn);
            return pawn;
        }

        Plant AddPlant(string key, ThingDef def, IEnumerable<IntVec3> candidates)
        {
            var cell = candidates.FirstOrFallback(candidate => footprint.TryReserve(new[] { candidate }, HskFixtureSurface.Soil),
                IntVec3.Invalid);
            if (!cell.IsValid) return null;
            var plant = (Plant)ThingMaker.MakeThing(def);
            plant.Growth = 0.75f;
            Keep(key, plant);
            GenSpawn.Spawn(plant, cell, map);
            return plant;
        }

        Building AddBuilding(string key, ThingDef def)
        {
            if (def == null || !typeof(Building).IsAssignableFrom(def.thingClass)) return null;
            var site = FindBuildingSite(map, footprint, def);
            return site.Building.IsValid ? Spawn(key, def, site.Building) : null;
        }

        Building Spawn(string key, ThingDef def, IntVec3 cell)
        {
            var thing = SpawnBuilding(map, def, cell, def.CanHaveFaction ? Faction.OfPlayer : null, created);
            Track(key, thing);
            return thing;
        }

        void Keep(string key, Thing thing)
        {
            created.Add(thing);
            Track(key, thing);
        }

        void Track(string key, Thing thing)
        {
            game.ExtraFixtures.Add("mp-controls-" + key, thing);
            game.ExtraIds.Add(thing.thingIDNumber);
        }
    }
}
