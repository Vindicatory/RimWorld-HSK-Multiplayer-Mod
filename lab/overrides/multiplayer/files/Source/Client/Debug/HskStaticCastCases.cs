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
    internal static readonly (string Name, string Definition, bool PawnTarget)[] StaticCastItems =
    [
        ("psychic-shock-lance", "Apparel_PsychicShockLance", true),
        ("psychic-insanity-lance", "Apparel_PsychicInsanityLance", true),
        ("shard-shock-lance", "Apparel_ShardPsychicShockLance", true),
        ("shard-insanity-lance", "Apparel_ShardPsychicInsanityLance", true),
        ("biomutation-lance", "Apparel_BiomutationLance", true),
        ("orbital-bombardment", "OrbitalTargeterBombardment", false),
        ("orbital-power-beam", "OrbitalTargeterPowerBeam", false),
        ("orbital-mech-cluster", "OrbitalTargeterMechCluster", false),
        ("tornado-generator", "TornadoGenerator", false),
    ];

    private static void PrepareStaticCastFixtures(HskFullGameplay game, Map map, HskFixtureFootprint<IntVec3> footprint,
        List<Thing> created)
    {
        var items = StaticCastItems.Select(item => (item.Name, item.PawnTarget,
                Definition: DefDatabase<ThingDef>.GetNamedSilentFail(item.Definition)))
            .Where(item => item.Definition?.Verbs?.Any(verb => typeof(Verb_CastBase).IsAssignableFrom(verb.verbClass)) == true)
            .ToArray();
        foreach (var item in items)
        {
            IntVec3 origin;
            if (item.PawnTarget)
            {
                var pair = footprint.ReserveAdjacentPair(CandidateCells(map),
                    cell => GenAdj.CardinalDirections.Select(offset => cell + offset));
                if (pair.Length == 0) continue;
                origin = pair[0];
                Keep(item.Name + "-target", SpawnPawn(map, pair[1], pawn => pawn.RaceProps.Humanlike &&
                    pawn.RaceProps.IsFlesh && !pawn.Downed && !pawn.kindDef.isBoss && pawn.BodySize <= 2.5f &&
                    pawn.GetStatValue(StatDefOf.PsychicSensitivity) > 0f, created));
            }
            else origin = Reserve(CandidateCells(map));
            if (!origin.IsValid) continue;
            var def = item.Definition;
            var caster = SpawnPawn(map, origin, pawn => !pawn.Downed && !pawn.WorkTagIsDisabled(WorkTags.Violent) &&
                (!def.IsApparel || ApparelUtility.HasPartsToWear(pawn, def)), created);
            Keep(item.Name, caster);
            var gear = (ThingWithComps)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
            created.Add(gear);
            if (gear is Apparel apparel)
                caster.apparel.Wear(apparel);
            else
                caster.equipment.AddEquipment(gear);
            caster.drafter.Drafted = true;
        }

        IntVec3 Reserve(IEnumerable<IntVec3> cells) => cells.FirstOrFallback(
            cell => footprint.TryReserve(new[] { cell }), IntVec3.Invalid);

        void Keep(string key, Pawn pawn)
        {
            game.ExtraFixtures.Add("mp-action-static-cast-" + key, pawn);
            game.ExtraIds.Add(pawn.thingIDNumber);
        }
    }
}

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> StaticCastCases()
        {
            foreach (var item in HskCommandFixtures.StaticCastItems)
                yield return ("mp-static-cast-" + item.Name, run => run.StaticCastOrder(item.Name, item.Definition, item.PawnTarget));
        }

        private Prepared StaticCastOrder(string key, string definition, bool pawnTarget)
        {
            if (ActionFixture("static-cast-" + key) is not Pawn { Spawned: true, Downed: false } caster)
                return Prepared.Skip("no-static-cast-fixture:" + definition);
            var apparel = caster.apparel.WornApparel.SingleOrDefault(item => item.def.defName == definition);
            var verbs = apparel != null ? apparel.GetComp<CompApparelVerbOwner>()?.AllVerbs :
                caster.equipment.AllEquipmentListForReading.SingleOrDefault(item => item.def.defName == definition)
                    ?.GetComp<CompEquippable>()?.AllVerbs;
            var command = Command(typeof(Verb_CastBase), nameof(Verb_CastBase.OrderForceTarget));
            var verb = verbs?.OfType<Verb_CastBase>().FirstOrDefault(candidate => candidate.CasterPawn == caster &&
                HskReplayCompatibility.SameImplementation(AccessTools.Method(candidate.GetType(),
                    nameof(Verb_CastBase.OrderForceTarget), new[] { typeof(LocalTargetInfo) }), command));
            if (verb == null) return Prepared.Skip("no-base-static-cast-verb:" + definition);

            bool CanAim(LocalTargetInfo aim) => verb.targetParams.CanTarget(aim.ToTargetInfo(map)) &&
                verb.CanHitTarget(aim) && verb.ValidateTarget(aim, showMessages: false);
            var cell = pawnTarget ? IntVec3.Invalid : GenRadial.RadialCellsAround(caster.Position, 12f, false).FirstOrFallback(
                candidate => candidate.InBounds(map) && !candidate.Fogged(map) && candidate.Standable(map) &&
                    CanAim(new LocalTargetInfo(candidate)), IntVec3.Invalid);
            var target = pawnTarget && ActionFixture("static-cast-" + key + "-target") is Pawn { Spawned: true, Downed: false } pawn
                ? new LocalTargetInfo(pawn) : new LocalTargetInfo(cell);
            if (!target.IsValid) return Prepared.Skip("no-static-cast-target:" + definition);
            if (!CanAim(target))
                return Prepared.Skip($"invalid-static-cast-target:{definition}:can-hit={verb.CanHitTarget(target)},valid={verb.ValidateTarget(target, false)}");

            colonyCleanup.Add((() => caster.jobs.AllJobs().Any(), () => HskFullGameplay.StopFixtureJob(caster)));
            var order = InvokeStep(pawnTarget ? 1 : 0, verb, command, () => new object[] { target },
                () => caster.jobs.AllJobs().Any(job => job.def == JobDefOf.UseVerbOnThingStatic && job.verbToUse == verb &&
                    job.targetA == target).ToString(), "True") with
            {
                Details = () =>
                {
                    HskFullGameplay.StopFixtureJob(caster);
                    return $"caster={caster.thingIDNumber}:item={definition}:target={target}";
                },
            };
            return new Prepared(new Queue<Step>(new[] { order }), caster.thingIDNumber);
        }
    }
}
