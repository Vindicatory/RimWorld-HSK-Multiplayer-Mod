using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareUtilityFixtures(HskFullGameplay game, Map map,
        HskFixtureFootprint<IntVec3> footprint, List<Thing> created)
    {
        ForComp("Locks.CompLock", "locks-door", 2, d => typeof(Building_Door).IsAssignableFrom(d.thingClass));
        ForComp("ArmorRacks.ThingComps.CompAssignableToPawn_ArmorRacks", "armor-rack", 2);
        ForComp("RimFridge.CompRefrigerator", "rimfridge", 1);
        PrepareSnapOut();
        PrepareCamp();

        void ForComp(string typeName, string name, int count, Predicate<ThingDef> matches = null)
        {
            var type = AccessTools.TypeByName(typeName);
            if (type == null) return;
            var def = DefDatabase<ThingDef>.AllDefsListForReading
                .Where(d => d.category == ThingCategory.Building && d.CanHaveFaction &&
                    d.comps?.Any(p => type.IsAssignableFrom(p.compClass)) == true && (matches == null || matches(d)))
                .OrderBy(d => d.Size.Area).ThenBy(d => d.defName, StringComparer.Ordinal).FirstOrDefault();
            if (def == null) return;
            for (int i = 0; i < count; i++)
            {
                var site = FindBuildingSite(map, footprint, def);
                if (!site.Building.IsValid) break;
                var thing = SpawnBuilding(map, def, site.Building, Faction.OfPlayer, created);
                Keep($"{name}-{i}", thing);
            }
        }

        void PrepareSnapOut()
        {
            if (DefDatabase<WorkGiverDef>.GetNamedSilentFail("SnapOut_CalmPawnDownWorkgiver") == null) return;
            var cell = CandidateCells(map).FirstOrFallback(c => footprint.TryReserve(new[] { c, c + IntVec3.East }), IntVec3.Invalid);
            if (!cell.IsValid) return;
            var counselor = SpawnPawn(map, cell, p => !p.WorkTypeIsDisabled(WorkTypeDefOf.Warden), created);
            var pawn = SpawnPawn(map, cell + IntVec3.East, created: created);
            if (pawn.mindState.mentalStateHandler.TryStartMentalState(MentalStateDefOf.Wander_Sad, forceWake: true, forced: true))
                pawn.mindState.lastAssignedInteractTime = int.MinValue / 2;
            Keep("snap-out-counselor", counselor);
            Keep("snap-out-pawn", pawn);

            var roomCell = CandidateCells(map).FirstOrFallback(c =>
                footprint.TryReserve(new CellRect(c.x, c.z, 9, 5).Cells), IntVec3.Invalid);
            if (!roomCell.IsValid) return;
            var room = new CellRect(roomCell.x, roomCell.z, 9, 5);
            var dividingWall = Enumerable.Range(1, 3).Select(z => roomCell + new IntVec3(4, 0, z));
            foreach (var position in room.EdgeCells.Concat(dividingWall))
                game.ExtraIds.Add(SpawnBuilding(map, ThingDefOf.Wall, position, Faction.OfPlayer, created).thingIDNumber);
            var bedDef = DefDatabase<ThingDef>.GetNamed("Bed");
            for (int i = 0; i < 2; i++)
            {
                var bed = (Building_Bed)SpawnBuilding(map, bedDef, roomCell + new IntVec3(1 + 4 * i, 0, 1), Faction.OfPlayer, created);
                game.ExtraIds.Add(bed.thingIDNumber);
                var sleeper = SpawnPawn(map, roomCell + new IntVec3(1 + 4 * i, 0, 3), created: created);
                if (sleeper.ownership.ClaimBedIfNonMedical(bed))
                    Keep(i == 0 ? "snap-out-safety-attempt" : "snap-out-safety-driver", sleeper);
                else
                    game.ExtraIds.Add(sleeper.thingIDNumber);
            }
            Keep("snap-out-recovery-driver", SpawnPawn(map, roomCell + new IntVec3(2, 0, 3), created: created));
        }

        void PrepareCamp()
        {
            if (AccessTools.TypeByName("Syrchalis_SetUpCamp.SetUpCamp_Utility") == null) return;
            var neighbors = new List<int>();
            IEnumerable<int> Neighbors(int tile)
            {
                neighbors.Clear();
                Find.WorldGrid.GetTileNeighbors(tile, neighbors);
                return neighbors;
            }
            int tile = HskFixtureFootprint<IntVec3>.FindCampTile(map.Tile, 6, Neighbors,
                candidate => !Find.WorldObjects.AnyWorldObjectAt(candidate) && TileFinder.IsValidTileForNewSettlement(candidate));
            if (tile < 0) return;
            var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false, allowFood: false, dontGiveWeapon: true));
            created.Add(pawn);
            game.TestCaravan = CaravanMaker.MakeCaravan(new[] { pawn }, Faction.OfPlayer, tile, addToWorldPawnsIfNotAlready: true);
        }

        void Keep(string name, Thing thing)
        {
            game.ExtraFixtures.Add(name, thing);
            game.ExtraIds.Add(thing.thingIDNumber);
        }
    }
}
