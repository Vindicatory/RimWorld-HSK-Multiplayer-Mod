using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Multiplayer.Client.Persistent;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareMultiplayerDlcFixtures(HskFullGameplay game, Map map,
        HskFixtureFootprint<IntVec3> footprint, List<Thing> created)
    {
        var origin = CandidateCells(map).FirstOrFallback(cell =>
            footprint.TryReserve(new CellRect(cell.x, cell.z, 4, 3).Cells), IntVec3.Invalid);
        if (!origin.IsValid) return;
        if (ModsConfig.BiotechActive)
        {
            var mother = SpawnPawn(map, origin, pawn => pawn.gender == Gender.Female, created);
            var partner = SpawnPawn(map, origin + IntVec3.East, pawn => pawn.gender == Gender.Male, created);
            mother.relations.AddDirectRelation(PawnRelationDefOf.Lover, partner);
            Keep("mp-dlc-mother", mother);
            Keep("mp-dlc-partner", partner);
            AddThing("mp-dlc-embryo", "HumanEmbryo", origin + IntVec3.North);
            AddThing("mp-dlc-genepack", "Genepack", origin + IntVec3.North + IntVec3.East);
            if (DefDatabase<ThingDef>.GetNamedSilentFail("GeneBank") is { } bankDef)
            {
                var site = FindBuildingSite(map, footprint, bankDef);
                if (site.Building.IsValid)
                {
                    var bank = SpawnBuilding(map, bankDef, site.Building, Faction.OfPlayer, created);
                    if (bank.GetComp<CompPowerTrader>() is { } power) power.PowerOn = true;
                    Keep("mp-dlc-gene-bank", bank);
                }
            }
        }
        if (ModsConfig.IdeologyActive)
            AddThing("mp-dlc-plantable", "GauranlenSeed", origin + new IntVec3(2, 0, 1));
        if (ModsConfig.AnomalyActive)
        {
            AddBuilding("mp-dlc-portal", "PitGate");
            AddBuilding("mp-dlc-psychic-spot", "PsychicRitualSpot");
        }
        if (ModsConfig.RoyaltyActive || ModsConfig.IdeologyActive)
        {
            var caster = SpawnPawn(map, origin + new IntVec3(3, 0, 1), created: created);
            if (DefDatabase<AbilityDef>.GetNamedSilentFail("Invisibility") is { } cast)
                caster.abilities.GainAbility(cast);
            var ritual = DefDatabase<AbilityDef>.AllDefsListForReading.FirstOrDefault(def =>
                def.comps?.Any(comp => typeof(CompAbilityEffect_StartRitual).IsAssignableFrom(comp.compClass)) == true);
            if (ritual != null)
                caster.abilities.GainAbility(ritual);
            Keep("mp-dlc-caster", caster);
        }

        void AddThing(string key, string name, IntVec3 cell)
        {
            if (DefDatabase<ThingDef>.GetNamedSilentFail(name) is not { } def) return;
            var thing = ThingMaker.MakeThing(def);
            created.Add(thing);
            GenSpawn.Spawn(thing, cell, map);
            Keep(key, thing);
        }

        void AddBuilding(string key, string name)
        {
            if (DefDatabase<ThingDef>.GetNamedSilentFail(name) is not { } def) return;
            var site = FindBuildingSite(map, footprint, def);
            if (site.Building.IsValid) Keep(key, SpawnBuilding(map, def, site.Building, created: created));
        }

        void Keep(string key, Thing thing)
        {
            game.ExtraFixtures[key] = thing;
            game.ExtraIds.Add(thing.thingIDNumber);
        }
    }
}

internal static partial class HskCommandScenarios
{
    private static void ResetDlcFixture(HskFullGameplay fixtures, SessionFixtureAction action)
    {
        if (action == SessionFixtureAction.ClearEmbryoBill)
        {
            var mother = (Pawn)fixtures.ExtraFixtures["mp-dlc-mother"];
            var embryo = (HumanEmbryo)fixtures.ExtraFixtures["mp-dlc-embryo"];
            foreach (var bill in mother.BillStack.Bills.Where(bill => bill.recipe == RecipeDefOf.ImplantEmbryo).ToArray())
                mother.BillStack.Delete(bill);
            embryo.implantTarget = null;
        }
        else if (fixtures.ExtraFixtures.GetValueOrDefault("mp-dlc-caster") is Pawn caster &&
            caster.CurJob?.verbToUse != null)
            caster.jobs.EndCurrentJob(JobCondition.InterruptForced);
    }

    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> DlcCases()
        {
            yield return ("mp-planting-spots", run => run.PlantingSpots());
            yield return ("mp-baby-food", run => run.BabyFood());
            yield return ("mp-genepack-loading", run => run.GenepackLoading());
            yield return ("mp-embryo-bill", run => run.EmbryoBill());
            yield return ("mp-pregnancy-approach", run => run.PregnancyPreference());
            yield return ("mp-interrupting-self-cast", run => run.SelfCast(false));
            yield return ("mp-ritual-ability-cast", run => run.SelfCast(true));
        }

        private Prepared PlantingSpots()
        {
            if (OrderFixture("mp-dlc-plantable") is not ThingWithComps seed || seed.GetComp<CompPlantable>() is not { } plantable)
                return Prepared.Skip("no-plantable-fixture");
            var cells = (IList)AccessTools.Field(typeof(CompPlantable), "plantCells").GetValue(plantable);
            var cell = seed.Position + IntVec3.East;
            var sync = Command(typeof(SyncMethods), "CompPlantable_AddCell");
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, null, sync, () => new object[] { cell, plantable },
                    () => cells.Contains(cell).ToString(), "True"),
            }), seed.thingIDNumber);
        }

        private Prepared BabyFood()
        {
            if (OrderFixture("mp-dlc-mother") is not Pawn pawn || pawn.foodRestriction == null ||
                ITab_Pawn_Feeding.BabyConsumableFoods.FirstOrDefault() is not { } food)
                return Prepared.Skip("no-baby-food-policy-fixture");
            var tracker = pawn.foodRestriction;
            var command = Command(typeof(SyncMethods), "SyncedSetBabyFoodAllowed");
            var settings = AccessTools.Field(typeof(Pawn_FoodRestrictionTracker), "allowedBabyFoodTypes");
            string Read() => (settings.GetValue(tracker) as IDictionary)?[food]?.ToString() ?? "unset";
            bool initial = Read() != "False";
            Step Toggle(int actor, bool value) => InvokeStep(actor, null, command, () => new object[] { tracker, food, value }, Read, value.ToString());
            return new Prepared(new Queue<Step>(new[] { Toggle(1, !initial), Toggle(0, initial) }), pawn.thingIDNumber);
        }

        private Prepared GenepackLoading()
        {
            if (OrderFixture("mp-dlc-genepack") is not Genepack pack ||
                OrderFixture("mp-dlc-gene-bank") is not ThingWithComps bank || bank.GetComp<CompGenepackContainer>() is not { } container)
                return Prepared.Skip("no-genepack-and-container");
            var command = Command(typeof(SyncMethods), "SyncDesiredGenepackState");
            Step Set(int actor, bool load) => InvokeStep(actor, null, command, () => new object[] { pack, container, load },
                () => $"{container.leftToLoad.Contains(pack)}/{ReferenceEquals(pack.targetContainer, bank)}", $"{load}/{load}");
            return new Prepared(new Queue<Step>(new[] { Set(1, true), Set(0, false) }), bank.thingIDNumber);
        }

        private Prepared EmbryoBill()
        {
            if (OrderFixture("mp-dlc-mother") is not Pawn { Spawned: true } pawn ||
                OrderFixture("mp-dlc-embryo") is not HumanEmbryo { Spawned: true } embryo)
                return Prepared.Skip("no-implantation-fixture");
            bool Assigned() => embryo.implantTarget == pawn && pawn.BillStack.Bills.Any(bill => bill.recipe == RecipeDefOf.ImplantEmbryo);
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, null, Command(typeof(SyncDelegates), "SyncedCreateImplantEmbryoBill"),
                    () => new object[] { pawn, embryo }, () => Assigned().ToString(), "True"),
                SessionFixtureStep(SessionFixtureAction.ClearEmbryoBill, () => Assigned().ToString(), "False"),
            }), embryo.thingIDNumber);
        }

        private Prepared PregnancyPreference()
        {
            if (OrderFixture("mp-dlc-mother") is not Pawn pawn || OrderFixture("mp-dlc-partner") is not Pawn partner)
                return Prepared.Skip("no-partner-fixture");
            int index = pawn.relations.DirectRelations.FindIndex(relation => relation.otherPawn == partner);
            if (index < 0) return Prepared.Skip("missing-partner-relation");
            var command = Command(typeof(SyncDelegates), "SyncedSetPregnancyApproach");
            var prior = pawn.relations.GetPregnancyApproachForPartner(partner);
            var next = Enum.GetValues(typeof(PregnancyApproach)).Cast<PregnancyApproach>().First(mode => mode != prior);
            Step Set(int actor, PregnancyApproach mode) => InvokeStep(actor, null, command,
                () => new object[] { pawn, index, mode }, () => pawn.relations.GetPregnancyApproachForPartner(partner).ToString(), mode.ToString());
            return new Prepared(new Queue<Step>(new[] { Set(1, next), Set(0, prior) }), pawn.thingIDNumber);
        }

        private Prepared SelfCast(bool ritual)
        {
            if (OrderFixture("mp-dlc-caster") is not Pawn { Spawned: true } pawn)
                return Prepared.Skip("no-spawned-caster-fixture");
            var ability = pawn.abilities.abilities.FirstOrDefault(value => ritual
                ? value.EffectComps.Any(effect => effect is CompAbilityEffect_StartRitual)
                : value.def.defName == "Invisibility");
            if (ability == null) return Prepared.Skip("no-ability-fixture");
            var verb = ability.verb;
            var entry = ritual ? Command(typeof(RedirectRitualDialogCast), "SyncedOpenDialog") :
                Command(typeof(SyncMethods), "SyncTargeterInterruptingSelfCast");
            string Cast() => pawn.jobs.AllJobs().Any(job => job.verbToUse == verb && job.targetA.Thing == pawn).ToString();
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, null, entry, () => ritual ? new object[] { ability, new LocalTargetInfo(pawn), LocalTargetInfo.Invalid } :
                    new object[] { verb, pawn }, Cast, "True"),
                SessionFixtureStep(SessionFixtureAction.ClearSelfCast, Cast, "False"),
            }), pawn.thingIDNumber);
        }
    }
}
