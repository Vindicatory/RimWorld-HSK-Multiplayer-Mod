using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareDlcSettingFixtures(HskFullGameplay game, Map map, HskFixtureFootprint<IntVec3> footprint,
        List<Thing> created)
    {
        Pawn mechanitor = null;
        if (ModsConfig.BiotechActive)
        {
            var pawnCell = ReserveCell();
            if (pawnCell.IsValid)
            {
                mechanitor = SpawnPawn(map, pawnCell, pawn => pawn.DevelopmentalStage.Adult() && pawn.genes != null, created);
                Keep("mechanitor", mechanitor);
                if (DefDatabase<GeneDef>.GetNamedSilentFail("Hemogenic") is { } hemogenic)
                    mechanitor.genes.AddGene(hemogenic, xenogene: true);
                if (DefDatabase<HediffDef>.GetNamedSilentFail("MechlinkImplant") is { } mechlink)
                    mechanitor.health.AddHediff(mechlink, mechanitor.health.hediffSet.GetBrain());
            }
            if (SpawnSettingPawn("carrier", "Mech_Warqueen", Faction.OfPlayer) is { } carrier &&
                mechanitor?.mechanitor is { } tracker)
            {
                mechanitor.relations.AddDirectRelation(PawnRelationDefOf.Overseer, carrier);
                if (tracker.GetControlGroup(carrier) == null)
                    tracker.AssignPawnControlGroup(carrier);
            }
            if (mechanitor?.mechanitor is { } overseer &&
                SpawnSettingPawn("disconnect-mech", "Mech_Lifter", Faction.OfPlayer) is { } lifter)
            {
                mechanitor.relations.AddDirectRelation(PawnRelationDefOf.Overseer, lifter);
                if (overseer.GetControlGroup(lifter) == null)
                    overseer.AssignPawnControlGroup(lifter);
            }
            AddBuilding("band-node", "BandNode");
            AddBuilding("gene-bank", "GeneBank");
        }

        AddBuilding("pen", "PenMarker");
        if (ModsConfig.IdeologyActive)
        {
            AddBuilding("supercharger", "NeuralSupercharger");
            if (DefDatabase<ThingDef>.GetNamedSilentFail("Plant_TreeGauranlen") is { } treeDef && ReserveCell() is { IsValid: true } treeCell)
            {
                var tree = ThingMaker.MakeThing(treeDef);
                created.Add(tree);
                GenSpawn.Spawn(tree, treeCell, map);
                Keep("tree", tree);
                if (mechanitor != null)
                    tree.TryGetComp<CompTreeConnection>()?.ConnectToPawn(mechanitor, 0.5f);
            }
        }

        if (ModsConfig.AnomalyActive)
        {
            AddBuilding("obelisk", "WarpedObelisk_Mutator", owned: false);
            if (AddBuilding("holding-platform", "HoldingPlatform") is Building_HoldingPlatform platform &&
                DefDatabase<PawnKindDef>.GetNamedSilentFail("Fingerspike") is { } kind)
            {
                var pawn = Generate(kind, Faction.OfEntities);
                created.Add(pawn);
                var holder = platform.GetDirectlyHeldThings();
                if (holder.TryAdd(pawn))
                {
                    pawn.TryGetComp<CompHoldingPlatformTarget>()?.Notify_HeldOnPlatform(holder);
                    Keep("entity", pawn);
                }
                else
                    pawn.Destroy(DestroyMode.Vanish);
            }
        }

        IntVec3 ReserveCell() => CandidateCells(map)
            .FirstOrFallback(cell => footprint.TryReserve(new[] { cell }), IntVec3.Invalid);

        Building AddBuilding(string key, string defName, bool owned = true)
        {
            if (DefDatabase<ThingDef>.GetNamedSilentFail(defName) is not { } def) return null;
            var site = FindBuildingSite(map, footprint, def);
            if (!site.Building.IsValid) return null;
            var building = SpawnBuilding(map, def, site.Building, owned && def.CanHaveFaction ? Faction.OfPlayer : null, created);
            Keep(key, building);
            return building;
        }

        Pawn SpawnSettingPawn(string key, string defName, Faction faction)
        {
            if (DefDatabase<PawnKindDef>.GetNamedSilentFail(defName) is not { } kind || !faction.def.humanlikeFaction)
                return null;
            var cell = ReserveCell();
            if (!cell.IsValid) return null;
            var pawn = Generate(kind, faction);
            created.Add(pawn);
            GenSpawn.Spawn(pawn, cell, map);
            Keep(key, pawn);
            return pawn;
        }

        Pawn Generate(PawnKindDef kind, Faction faction) => PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction,
            forceGenerateNewPawn: true, canGeneratePawnRelations: false, allowFood: false, allowAddictions: false));

        void Keep(string key, Thing thing)
        {
            game.ExtraFixtures.Add("mp-setting-" + key, thing);
            game.ExtraIds.Add(thing.thingIDNumber);
        }
    }
}
