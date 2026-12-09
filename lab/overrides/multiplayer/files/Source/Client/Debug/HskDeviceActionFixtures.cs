using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static bool PrepareGeneDonor(Building_GeneExtractor extractor, Pawn pawn)
    {
        if (pawn.genes is not { } genes) return false;
        var supplement = HskGeneDonor.Supplement(genes.GenesListForReading.Select(gene => gene.def),
            DefDatabase<GeneDef>.AllDefsListForReading.Where(gene => gene.prerequisite == null)
                .OrderBy(gene => gene.defName, System.StringComparer.Ordinal),
            gene => gene.passOnDirectly, gene => gene.biostatArc == 0);
        if (supplement != null) genes.AddGene(supplement, xenogene: false);
        if (extractor.GetComp<CompPowerTrader>() is { } power) power.PowerOn = true;
        return extractor.CanAcceptPawn(pawn).Accepted;
    }

    private static void PrepareDeviceActionFixtures(HskFullGameplay game, Map map, HskFixtureFootprint<IntVec3> footprint,
        List<Thing> created)
    {
        if (ModsConfig.BiotechActive)
        {
            var assembler = AddBuilding<Building_GeneAssembler>("assembler", "GeneAssembler");
            if (DefDatabase<ThingDef>.GetNamedSilentFail("Genepack") is { } packDef &&
                DefDatabase<GeneDef>.GetNamedSilentFail("Robust") is { } gene)
            {
                var nearAssembler = assembler == null ? null : CandidateCells(map)
                    .Where(cell => cell.InHorDistOf(assembler.Position, 5f));
                var bankBuilding = AddBuilding<Building>("gene-bank", "GeneBank", nearAssembler);
                if (bankBuilding == null && nearAssembler != null)
                    bankBuilding = AddBuilding<Building>("gene-bank", "GeneBank");
                if (bankBuilding?.GetComp<CompGenepackContainer>() is { } bank)
                {
                    var packed = (Genepack)ThingMaker.MakeThing(packDef);
                    packed.Initialize(new List<GeneDef> { gene });
                    TrackContained("bank-pack", bank.GetDirectlyHeldThings(), packed);
                    var menuPack = (Genepack)ThingMaker.MakeThing(packDef);
                    menuPack.Initialize(new List<GeneDef> { gene });
                    TrackContained("bank-menu-pack", bank.GetDirectlyHeldThings(), menuPack);
                }
                var cell = ReserveCell();
                if (cell.IsValid)
                {
                    var loose = (Genepack)ThingMaker.MakeThing(packDef);
                    loose.Initialize(new List<GeneDef> { gene });
                    Keep("loose-pack", loose);
                    GenSpawn.Spawn(loose, cell, map);
                }
            }

            if (AddBuilding<Building_GeneExtractor>("extractor-running", "GeneExtractor") is { } running &&
                AddColonist("extractor-occupant") is { } occupant && PrepareGeneDonor(running, occupant))
                running.TryAcceptPawn(occupant);
            if (AddBuilding<Building_GeneExtractor>("extractor-loading", "GeneExtractor") is { } loading &&
                AddColonist("extractor-passenger") is { } passenger && PrepareGeneDonor(loading, passenger))
                loading.selectedPawn = passenger;

            var vacantVat = AddBuilding<Building_GrowthVat>("vat-loading", "GrowthVat");
            if (vacantVat != null && DefDatabase<ThingDef>.GetNamedSilentFail("HumanEmbryo") is { } embryoDef)
            {
                var cell = ReserveCell();
                if (cell.IsValid)
                {
                    var embryo = ThingMaker.MakeThing(embryoDef);
                    Keep("embryo", embryo);
                    GenSpawn.Spawn(embryo, cell, map);
                }
            }
            if (AddBuilding<Building_GrowthVat>("vat-growing", "GrowthVat") is { } occupiedVat &&
                AddColonist("vat-child", child: true) is { } child && occupiedVat.CanAcceptPawn(child).Accepted)
            {
                occupiedVat.selectedPawn = child;
                occupiedVat.TryAcceptPawn(child);
            }

            if (AddBuilding<Building_SubcoreScanner>("scanner", "SubcoreSoftscanner") is { } scanner)
            {
                var ingredients = scanner.def.building.subcoreScannerFixedIngredients;
                var ingredient = ingredients?.SelectMany(item => item.filter.AllowedThingDefs)
                    .OrderBy(def => def.defName, System.StringComparer.Ordinal).FirstOrDefault();
                if (ingredient != null)
                    TrackContained("scanner-ingredient", scanner.GetDirectlyHeldThings(), ThingMaker.MakeThing(ingredient));
            }

            if (AddBuilding<Building>("atomizer", "WastepackAtomizer")?.GetComp<CompAtomizer>() is { } atomizer)
                TrackContained("wastepack", atomizer.GetDirectlyHeldThings(), ThingMaker.MakeThing(atomizer.Props.thingDef));

            if (DefDatabase<GeneDef>.GetNamedSilentFail("Deathrest") is { } deathrest && AddColonist("sleeper") is { } sleeper)
            {
                sleeper.genes.AddGene(deathrest, xenogene: true);
                sleeper.health.AddHediff(HediffDefOf.Deathrest);
            }
        }

        if (ModsConfig.IdeologyActive && Find.FactionManager.AllFactionsVisible.FirstOrDefault(faction =>
                !faction.IsPlayer && faction.def.humanlikeFaction && faction.ideos?.PrimaryIdeo != null &&
                !faction.HostileTo(Faction.OfPlayer)) is { } visitorFaction)
        {
            AddColonist("conversion-prisoner", faction: visitorFaction)?.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Prisoner);
            if (AddColonist("execution-cancel-slave", faction: visitorFaction) is { } slave)
            {
                slave.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Slave);
                slave.guest.slaveInteractionMode = SlaveInteractionModeDefOf.Execute;
            }
        }

        if (ModsConfig.AnomalyActive)
        {
            if (AddBuilding<Building_BioferriteHarvester>("harvester", "BioferriteHarvester") is { } harvester)
                harvester.containedBioferrite = 4.5f;
            if (DefDatabase<HediffDef>.GetNamedSilentFail("DeathRefusal") is { } refusal &&
                AddColonist("death-refusal-pawn") is { } patient)
            {
                patient.health.AddHediff(refusal);
                patient.Kill(null);
                if (patient.Corpse is { } corpse) Keep("death-refusal-corpse", corpse);
            }
        }

        IntVec3 ReserveCell() => CandidateCells(map)
            .FirstOrFallback(cell => footprint.TryReserve(new[] { cell }), IntVec3.Invalid);

        Pawn AddColonist(string key, bool child = false, Faction faction = null)
        {
            var cell = ReserveCell();
            if (!cell.IsValid) return null;
            var request = new PawnGenerationRequest(PawnKindDefOf.Colonist, faction ?? Faction.OfPlayer, forceGenerateNewPawn: true,
                canGeneratePawnRelations: false, allowFood: false, allowAddictions: false, dontGiveWeapon: true,
                fixedBiologicalAge: child ? 8f : null, fixedChronologicalAge: child ? 8f : null,
                developmentalStages: child ? DevelopmentalStage.Child : DevelopmentalStage.Adult,
                validatorPreGear: pawn => pawn.RaceProps.Humanlike && pawn.genes != null);
            var pawn = PawnGenerator.GeneratePawn(request);
            Keep(key, pawn);
            GenSpawn.Spawn(pawn, cell, map);
            return pawn;
        }

        T AddBuilding<T>(string key, string defName, IEnumerable<IntVec3> candidates = null) where T : Building
        {
            if (DefDatabase<ThingDef>.GetNamedSilentFail(defName) is not { } def || !typeof(T).IsAssignableFrom(def.thingClass))
                return null;
            var site = FindBuildingSite(map, footprint, def, candidates);
            if (!site.Building.IsValid) return null;
            var building = (T)SpawnBuilding(map, def, site.Building, def.CanHaveFaction ? Faction.OfPlayer : null, created);
            game.ExtraFixtures.Add("mp-device-" + key, building);
            game.ExtraIds.Add(building.thingIDNumber);
            if (building.GetComp<CompPowerTrader>() is { } power) power.PowerOn = true;
            return building;
        }

        void TrackContained(string key, ThingOwner holder, Thing item)
        {
            if (holder.TryAdd(item, canMergeWithExistingStacks: false))
                Keep(key, item);
            else
                item.Destroy();
        }

        void Keep(string key, Thing thing)
        {
            created.Add(thing);
            game.ExtraFixtures.Add("mp-device-" + key, thing);
            game.ExtraIds.Add(thing.thingIDNumber);
        }
    }
}
