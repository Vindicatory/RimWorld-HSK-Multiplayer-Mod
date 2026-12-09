using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareMapActionFixtures(HskFullGameplay game, Map map, HskFixtureFootprint<IntVec3> footprint,
        List<Thing> created)
    {
        var cell = ReserveCell();
        Pawn actor = null;
        if (cell.IsValid)
        {
            actor = SpawnPawn(map, cell, pawn => pawn.RaceProps.Humanlike && pawn.DevelopmentalStage.Adult(),
                created);
            Keep("colonist", actor);
            if (ModsConfig.RoyaltyActive && Faction.OfEmpire is { } empire &&
                DefDatabase<RoyalTitleDef>.GetNamedSilentFail("Acolyte") is { } title)
                actor.royalty?.SetTitle(empire, title, grantRewards: false, sendLetter: false);
            if (ModsConfig.BiotechActive && DefDatabase<GeneDef>.GetNamedSilentFail("Deathrest") is { } deathrest)
                actor.genes?.AddGene(deathrest, xenogene: true);
            Inventory("drop", ThingDefOf.Steel);
            Inventory("meal", DefDatabase<ThingDef>.GetNamedSilentFail("MealSurvivalPack"));
            if (DefDatabase<ThingDef>.GetNamedSilentFail("Apparel_Duster") is { } coatDef && actor.apparel != null)
            {
                var coat = (Apparel)ThingMaker.MakeThing(coatDef, GenStuff.DefaultStuffFor(coatDef));
                if (ApparelUtility.HasPartsToWear(actor, coatDef))
                {
                    created.Add(coat);
                    actor.apparel.Wear(coat);
                    actor.outfits?.forcedHandler.SetForced(coat, true);
                    Keep("forced-apparel", coat);
                }
                else coat.Destroy();
            }
        }

        if (DefDatabase<PawnKindDef>.GetNamedSilentFail("Husky") is { } kind && ReserveCell() is { IsValid: true } animalCell)
        {
            var animal = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, Faction.OfPlayer,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false, allowFood: false, allowAddictions: false,
                validatorPreGear: pawn => pawn.DevelopmentalStage.Adult()));
            created.Add(animal);
            GenSpawn.Spawn(animal, animalCell, map);
            if (animal.training is { } training)
            {
                training.SetWantedRecursive(TrainableDefOf.Obedience, true);
                training.Train(TrainableDefOf.Obedience, actor, complete: true);
                if (DefDatabase<TrainableDef>.GetNamedSilentFail("Haul") is { } haul)
                    training.SetWantedRecursive(haul, false);
            }
            Keep("trained-animal", animal);
        }

        if (ModsConfig.RoyaltyActive)
        {
            AddBuilding("meditation-spot", "MeditationSpot");
            AddBuilding("throne", "Throne");
        }
        if (ModsConfig.BiotechActive)
            AddBuilding("deathrest-casket", "DeathrestCasket");
        AddBuilding("grave", "Grave");
        AddBuilding("pen", "PenMarker");
        AddBuilding("trade-beacon", "OrbitalTradeBeacon", zoneRadius: 7.9f);
        AddBuilding("sun-lamp", "SunLamp", needsGrowingCells: true);
        if (DefDatabase<ThingDef>.GetNamedSilentFail("SunLamp")?.thingClass?.FullName == "SK.Building_SunLamp")
            AddBuilding("stock-sun-lamp", "HSKLabNative_SunLamp", needsGrowingCells: true);
        if (PrepareQuarryAssignmentFixture(map, footprint, created) is { } quarry)
            Keep("quarry", quarry);
        PrepareStaticCastFixtures(game, map, footprint, created);

        IntVec3 ReserveCell() => CandidateCells(map)
            .FirstOrFallback(candidate => footprint.TryReserve(new[] { candidate }), IntVec3.Invalid);

        void AddBuilding(string key, string defName, float zoneRadius = 0f, bool needsGrowingCells = false)
        {
            if (DefDatabase<ThingDef>.GetNamedSilentFail(defName) is not { } def) return;
            var candidates = CandidateCells(map);
            if (needsGrowingCells)
                zoneRadius = def.specialDisplayRadius;
            if (zoneRadius > 0f)
                candidates = candidates.Where(candidate => GenRadial.RadialCellsAround(candidate, zoneRadius, true)
                    .Where(adjacent => adjacent.InBounds(map)).All(adjacent => map.zoneManager.ZoneAt(adjacent) == null));
            var site = FindBuildingSite(map, footprint, def, candidates, needsPlantingSpace: needsGrowingCells);
            if (site.Building.IsValid)
                Keep(key, SpawnBuilding(map, def, site.Building, Faction.OfPlayer, created));
        }

        void Inventory(string key, ThingDef def)
        {
            if (def == null || actor?.inventory == null) return;
            var thing = ThingMaker.MakeThing(def);
            if (!actor.inventory.innerContainer.TryAdd(thing, canMergeWithExistingStacks: false))
            {
                thing.Destroy();
                return;
            }
            created.Add(thing);
            Keep(key, thing);
        }

        void Keep(string key, Thing thing)
        {
            game.ExtraFixtures.Add("mp-action-" + key, thing);
            game.ExtraIds.Add(thing.thingIDNumber);
        }
    }
}
