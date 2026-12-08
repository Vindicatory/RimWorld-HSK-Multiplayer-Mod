using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareCargoActionFixtures(HskFullGameplay game, Map map, HskFixtureFootprint<IntVec3> footprint,
        List<Thing> created, System.Action<Zone_Stockpile> trackStockpile)
    {
        if (AddBuilding<Building_Grave>("grave", "Grave") is { } grave &&
            DefDatabase<PawnKindDef>.GetNamedSilentFail("Husky") is { } animalKind)
        {
            var animal = PawnGenerator.GeneratePawn(new PawnGenerationRequest(animalKind,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false, allowFood: false, allowAddictions: false));
            animal.health.SetDead();
            if (animal.MakeCorpse(null, null) is { } corpse)
                AddHeld("grave-payload", grave.GetDirectlyHeldThings(), corpse);
            else
                animal.Destroy();
        }

        AddSleeper<Building_CryptosleepCasket>("cryptosleep", "CryptosleepCasket");
        AddSleeper<Building_AncientCryptosleepCasket>("ancient-cryptosleep", "AncientCryptosleepCasket");
        if (AddBuilding<Building_Crate>("crate", "AncientHermeticCrate") is { } crate)
            FillCasket("crate-payload", crate, ThingMaker.MakeThing(ThingDefOf.Silver));

        if (AddBuilding<Building>("pod", "TransportPod")?.GetComp<CompTransporter>() is { } pod)
        {
            var loaded = ThingMaker.MakeThing(ThingDefOf.Steel);
            AddHeld("pod-held", pod.GetDirectlyHeldThings(), loaded);
            var cell = CandidateCells(map).FirstOrFallback(candidate => footprint.TryReserve(new[] { candidate }), IntVec3.Invalid);
            if (cell.IsValid)
            {
                var storage = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, map.zoneManager) { label = "HSK pod cargo" };
                map.zoneManager.RegisterZone(storage);
                trackStockpile(storage);
                storage.AddCell(cell);
                storage.settings.filter.SetDisallowAll();
                storage.settings.filter.SetAllow(ThingDefOf.WoodLog, true);
                var stock = ThingMaker.MakeThing(ThingDefOf.WoodLog);
                stock.stackCount = 4;
                Keep("pod-stock", stock);
                GenSpawn.Spawn(stock, cell, map);
                stock.SetForbidden(false, false);
            }
        }

        if (ModsConfig.BiotechActive && AddBuilding<Building>("gene-bank", "GeneBank")?.GetComp<CompGenepackContainer>() is { } bank &&
            DefDatabase<ThingDef>.GetNamedSilentFail("Genepack") is { } packDef &&
            DefDatabase<GeneDef>.GetNamedSilentFail("Robust") is { } gene)
        {
            var pack = (Genepack)ThingMaker.MakeThing(packDef);
            pack.Initialize(new List<GeneDef> { gene });
            AddHeld("gene-pack", bank.GetDirectlyHeldThings(), pack);
        }

        if (DefDatabase<ThingDef>.GetNamedSilentFail("Stool") is { installBlueprintDef: not null } &&
            AddBuilding<Building>("reinstall-source", "Stool") is { } stool)
        {
            var target = FindBuildingSite(map, footprint, stool.def);
            if (target.Building.IsValid)
                Keep("reinstall-blueprint", GenConstruct.PlaceBlueprintForReinstall(stool, target.Building, map,
                    Rot4.North, Faction.OfPlayer, sendBPSpawnedSignal: false));
        }

        void AddSleeper<T>(string key, string defName) where T : Building_Casket
        {
            if (AddBuilding<T>(key, defName) is not { } casket) return;
            var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false, dontGiveWeapon: true, allowFood: false, allowAddictions: false));
            FillCasket(key + "-payload", casket, pawn);
        }

        void FillCasket(string key, Building_Casket casket, Thing content)
        {
            if (casket.TryAcceptThing(content, allowSpecialEffects: false))
                Keep(key, content);
            else
                content.Destroy();
        }

        void AddHeld(string key, ThingOwner holder, Thing content)
        {
            if (holder.TryAdd(content, canMergeWithExistingStacks: false))
                Keep(key, content);
            else
                content.Destroy();
        }

        T AddBuilding<T>(string key, string defName) where T : Building
        {
            if (DefDatabase<ThingDef>.GetNamedSilentFail(defName) is not { } def ||
                !typeof(T).IsAssignableFrom(def.thingClass))
                return null;
            var site = FindBuildingSite(map, footprint, def);
            if (!site.Building.IsValid) return null;
            var building = (T)SpawnBuilding(map, def, site.Building, def.CanHaveFaction ? Faction.OfPlayer : null, created);
            game.ExtraFixtures.Add("mp-cargo-" + key, building);
            game.ExtraIds.Add(building.thingIDNumber);
            return building;
        }

        void Keep(string key, Thing thing)
        {
            created.Add(thing);
            game.ExtraFixtures.Add("mp-cargo-" + key, thing);
            game.ExtraIds.Add(thing.thingIDNumber);
        }
    }
}
