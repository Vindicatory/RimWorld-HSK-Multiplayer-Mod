using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PreparePawnOrderFixtures(HskFullGameplay game, Map map, HskFixtureFootprint<IntVec3> footprint,
        List<Thing> created)
    {
        var visitor = Find.FactionManager.AllFactionsVisible.Where(faction =>
            !faction.IsPlayer && !faction.HostileTo(Faction.OfPlayer) && !faction.defeated && faction.def.humanlikeFaction)
            .OrderBy(faction => faction.loadID).FirstOrDefault();
        var worker = AddPawn("worker");
        AddPawn("soldier", drafted: true);
        if (visitor != null)
        {
            AddPawn("visitor", visitor);
            AddPawn("detainee", visitor, downed: true);
            if (ModsConfig.IdeologyActive && AddPawn("slave", visitor, downed: true) is { } slave)
                slave.guest.SetGuestStatus(Faction.OfPlayer, GuestStatus.Slave);
            AddPawn("prison-carrier", drafted: true);
            AddPawn("carried-detainee", visitor, downed: true);
        }
        AddPawn("patient", downed: true);
        AddPawn("carrier", drafted: true);
        AddPawn("passenger", downed: true);
        if (DefDatabase<HediffDef>.GetNamedSilentFail("Bruise") is { } bruiseDef && AddPawn("resting") is { } resting)
        {
            var bruise = HediffMaker.MakeHediff(bruiseDef, resting, resting.RaceProps.body.corePart);
            bruise.Severity = 12f;
            resting.health.AddHediff(bruise);
        }

        AddBed("hospital", BedOwnerType.Colonist, medical: true);
        AddPrisonRoom();
        if (ModsConfig.IdeologyActive)
            AddBed("slave-bed", BedOwnerType.Slave);
        AddBuilding("casket", "CryptosleepCasket");
        if (AddThing("targetable-serum", "MechSerumResurrector")?.TryGetComp<CompTargetable>() != null)
        {
            AddPawn("targetable-caster");
            foreach (string key in new[] { "targetable-corpse-a", "targetable-corpse-b" })
            {
                if (AddPawn(key + "-pawn") is not { } patient) continue;
                patient.Kill(null);
                if (patient.Corpse is { } corpse) Keep(key, corpse);
            }
        }
        if (worker != null && DefDatabase<ThingDef>.GetNamedSilentFail("Apparel_SmokepopBelt") is { } beltDef &&
            beltDef.GetCompProperties<CompProperties_ApparelReloadable>()?.ammoDef is { } ammoDef &&
            AddThing("belt-ammo", ammoDef.defName, count: 30) != null)
        {
            var belt = (Apparel)ThingMaker.MakeThing(beltDef, GenStuff.DefaultStuffFor(beltDef));
            Keep("belt", belt);
            belt.GetComp<CompApparelReloadable>().remainingCharges = 0;
            worker.apparel.Wear(belt, dropReplacedApparel: false);
        }

        if (ModsConfig.AnomalyActive && DefDatabase<PawnKindDef>.GetNamedSilentFail("Sightstealer") is { } kind)
        {
            bool hasPlatform = Find.Anomaly.hasBuiltHoldingPlatform;
            try
            {
                AddBuilding("platform", "HoldingPlatform");
                var otherPlatform = AddBuilding("other-platform", "HoldingPlatform");
                if (AddEntity("entity", kind)?.TryGetComp<CompHoldingPlatformTarget>() is { } pending)
                    pending.targetHolder = otherPlatform;
                AddPawn("entity-carrier", drafted: true);
                AddEntity("carried-entity", kind);
                AddHeldEntity("occupied-platform", "held-entity", otherPlatform);
                AddHeldEntity("transfer-source-platform", "transfer-entity", null);
                AddBuilding("transfer-destination-platform", "HoldingPlatform");
                UnlockFixtureStudy(AddThing("study-sample", "MonolithFragment"));

                void AddHeldEntity(string platformKey, string entityKey, Building destination)
                {
                    if (AddBuilding(platformKey, "HoldingPlatform") is not Building_HoldingPlatform platform ||
                        AddEntity(entityKey, kind) is not { } entity ||
                        entity.TryGetComp<CompHoldingPlatformTarget>() is not { } transfer)
                        return;
                    entity.DeSpawn();
                    if (!platform.GetDirectlyHeldThings().TryAdd(entity, canMergeWithExistingStacks: false))
                        throw new InvalidOperationException($"Could not stage {entityKey} on its holding platform.");
                    transfer.targetHolder = destination;
                }
            }
            finally
            {
                Find.Anomaly.hasBuiltHoldingPlatform = hasPlatform;
            }
        }

        if (ModsConfig.BiotechActive)
        {
            if (ReserveCell() is { IsValid: true } surrogateCell)
                Generate("surrogate", PawnKindDefOf.Colonist, Faction.OfPlayer, surrogateCell,
                    pawn => pawn.genes != null, gender: Gender.Female, age: 45f);
            AddThing("embryo", "HumanEmbryo");
            if (AddThing("ovum", "HumanOvum") is HumanOvum ovum && game.ExtraFixtures.GetValueOrDefault("mp-dlc-mother") is Pawn mother)
                ovum.GetComp<CompHasPawnSources>().AddSource(mother);
            if (AddThing("xenogerm", "Xenogerm") is Xenogerm xenogerm && DefDatabase<GeneDef>.GetNamedSilentFail("Robust") is { } gene)
            {
                xenogerm.geneSet = new GeneSet();
                xenogerm.geneSet.AddGene(gene);
                xenogerm.xenotypeName = "Quicktest genotype";
                xenogerm.iconDef = XenotypeIconDefOf.Basic;
            }
            AddBuilding("extractor", "GeneExtractor");
            AddBuilding("confirm-extractor", "GeneExtractor");
            if (AddPawn("donor") is { } donor)
                donor.health.AddHediff(HediffDefOf.XenogermReplicating);
        }

        if (ModsConfig.RoyaltyActive)
            StartCarrying(AddPawn("shuttle-carrier", drafted: true), AddPawn("shuttle-passenger", downed: true));

        IntVec3 ReserveCell() => CandidateCells(map).FirstOrFallback(cell => footprint.TryReserve(new[] { cell }), IntVec3.Invalid);

        Pawn AddPawn(string key, Faction faction = null, bool downed = false, bool drafted = false)
        {
            var cell = ReserveCell();
            if (!cell.IsValid) return null;
            var pawn = faction == null ? SpawnPawn(map, cell, candidate => candidate.guest != null &&
                !candidate.WorkTypeIsDisabled(WorkTypeDefOf.Hauling), created)
                : Generate(key, PawnKindDefOf.Colonist, faction, cell, candidate => candidate.guest != null);
            if (faction == null) Track(key, pawn);
            if (downed) Down(pawn);
            if (drafted) pawn.drafter.Drafted = true;
            return pawn;
        }

        Pawn AddEntity(string key, PawnKindDef kind)
        {
            var cell = ReserveCell();
            if (!cell.IsValid) return null;
            var entity = Generate(key, kind, Faction.OfEntities, cell);
            UnlockFixtureStudy(entity);
            Down(entity);
            return entity;
        }

        static void UnlockFixtureStudy(Thing thing)
        {
            if (thing?.TryGetComp<CompStudiable>() is not { } study || study.Props.minMonolithLevelForStudy == 0) return;
            // Use the native commands before the colony activates its monolith. Keep the shared def intact.
            var clone = (CompProperties_Studiable)AccessTools.Method(typeof(object), "MemberwiseClone").Invoke(study.Props, null);
            clone.minMonolithLevelForStudy = 0;
            study.props = clone;
        }

        Pawn Generate(string key, PawnKindDef kind, Faction faction, IntVec3 cell, Predicate<Pawn> validator = null,
            Gender? gender = null, float? age = null)
        {
            var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, forceGenerateNewPawn: true,
                canGeneratePawnRelations: false, allowFood: false, allowAddictions: false, dontGiveWeapon: true,
                validatorPreGear: validator, developmentalStages: DevelopmentalStage.Adult,
                fixedGender: gender, fixedBiologicalAge: age, fixedChronologicalAge: age));
            Keep(key, pawn);
            GenSpawn.Spawn(pawn, cell, map);
            return pawn;
        }

        void AddBed(string key, BedOwnerType owner, bool medical = false)
        {
            if (AddBuilding(key, "Bed") is not Building_Bed bed) return;
            bed.ForOwnerType = owner;
            bed.Medical = medical;
        }

        void AddPrisonRoom()
        {
            var def = DefDatabase<ThingDef>.GetNamed("Bed");
            var center = CandidateCells(map).FirstOrFallback(cell =>
                footprint.TryReserve(CellRect.CenteredOn(cell, 3).Cells), IntVec3.Invalid);
            if (!center.IsValid) return;
            var entrance = center + IntVec3.South * 2;
            foreach (var edge in CellRect.CenteredOn(center, 2).EdgeCells)
                game.ExtraIds.Add(SpawnBuilding(map, edge == entrance ? ThingDefOf.Door : ThingDefOf.Wall,
                    edge, Faction.OfPlayer, created).thingIDNumber);
            var bed = (Building_Bed)SpawnBuilding(map, def, center, Faction.OfPlayer, created);
            bed.ForOwnerType = BedOwnerType.Prisoner;
            // The owner setter dirties room stats. The shape notification also recomputes IsPrisonCell.
            var room = bed.GetRoom();
            bed.GetDistrict()?.Notify_RoomShapeOrContainedBedsChanged();
            room?.Notify_RoomShapeChanged();
            if (room?.IsPrisonCell != true)
                Log.Warning($"HSK prison fixture at {center} has no prison room (proper={room?.ProperRoom}, edge={room?.TouchesMapEdge}).");
            Track("prison-bed", bed);
        }

        Building AddBuilding(string key, string defName)
        {
            if (DefDatabase<ThingDef>.GetNamedSilentFail(defName) is not { } def || !typeof(Building).IsAssignableFrom(def.thingClass))
                return null;
            var site = FindBuildingSite(map, footprint, def);
            if (!site.Building.IsValid) return null;
            var building = SpawnBuilding(map, def, site.Building, def.CanHaveFaction ? Faction.OfPlayer : null, created);
            Track(key, building);
            if (building.GetComp<CompPowerTrader>() is { } power) power.PowerOn = true;
            return building;
        }

        Thing AddThing(string key, string defName, int count = 1)
        {
            if (DefDatabase<ThingDef>.GetNamedSilentFail(defName) is not { } def) return null;
            var cell = ReserveCell();
            if (!cell.IsValid) return null;
            var thing = ThingMaker.MakeThing(def);
            thing.stackCount = Math.Min(count, def.stackLimit);
            Keep(key, thing);
            GenSpawn.Spawn(thing, cell, map);
            return thing;
        }

        static void Down(Pawn pawn)
        {
            if (pawn.Downed) return;
            pawn.health.forceDowned = true;
            pawn.health.MakeDowned(null, null);
        }

        static void StartCarrying(Pawn carrier, Pawn passenger)
        {
            if (carrier != null && passenger != null)
                HskCommandScenarios.PrepareFixtureCarry(carrier, passenger);
        }

        void Keep(string key, Thing thing)
        {
            created.Add(thing);
            Track(key, thing);
        }

        void Track(string key, Thing thing)
        {
            game.ExtraFixtures.Add("mp-pawn-order-" + key, thing);
            game.ExtraIds.Add(thing.thingIDNumber);
        }
    }
}
