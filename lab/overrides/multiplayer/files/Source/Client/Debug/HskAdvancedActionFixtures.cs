using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareAdvancedActionFixtures(HskFullGameplay game, Map map, HskFixtureFootprint<IntVec3> footprint,
        List<Thing> created)
    {
        if (ModsConfig.RoyaltyActive || ModsConfig.IdeologyActive || ModsConfig.AnomalyActive)
        {
            var hub = CandidateCells(map).FirstOrFallback(cell => footprint.TryReserve(CellRect.CenteredOn(cell, 2).Cells), IntVec3.Invalid);
            if (!hub.IsValid) return;
            var worker = SpawnPawn(map, hub, pawn => pawn.DevelopmentalStage.Adult() &&
                (!ModsConfig.RoyaltyActive || pawn.GetStatValue(StatDefOf.PsychicSensitivity) > 0f) &&
                !pawn.WorkTagIsDisabled(WorkTags.Violent) && !pawn.WorkTypeIsDisabled(WorkTypeDefOf.Research) &&
                pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation), created);
            Track("worker", worker);

            if (CandidateCells(map).FirstOrFallback(cell => footprint.TryReserve(CellRect.CenteredOn(cell, 3).Cells), IntVec3.Invalid) is { IsValid: true } aidCell)
                game.RoyalAidCell = aidCell;
            if (ModsConfig.RoyaltyActive)
            {
                var psycasts = new[] { "Invisibility", "Beckon", "Skip", "Farskip" }
                    .Select(name => DefDatabase<AbilityDef>.GetNamedSilentFail(name)).Where(def => def != null).ToArray();
                if (psycasts.Length != 0)
                {
                    // The first native call installs a level-one link regardless of the requested offset.
                    HskPsycastFixture.EnsureLevel(psycasts.Max(def => def.level), () => worker.GetPsylinkLevel(),
                        offset => worker.ChangePsylinkLevel(offset, sendLetter: false));
                    worker.psychicEntropy.OffsetPsyfocusDirectly(1f);
                    foreach (var cast in psycasts) worker.abilities.GainAbility(cast);
                }
                var jumpPack = DefDatabase<ThingDef>.AllDefsListForReading.FirstOrDefault(def =>
                    def.IsApparel && def.Verbs?.Any(verb => verb.verbClass == typeof(Verb_Jump)) == true);
                if (jumpPack != null && ApparelUtility.HasPartsToWear(worker, jumpPack))
                {
                    var apparel = (Apparel)ThingMaker.MakeThing(jumpPack, GenStuff.DefaultStuffFor(jumpPack));
                    Track("jump-pack", apparel);
                    worker.apparel.Wear(apparel);
                }
                if (HskFullQuicktest.Scheduled("mp-target-psycast-invisibility") &&
                    worker.abilities.abilities.FirstOrDefault(a => a.def.defName == "Invisibility") is { } invisibility)
                {
                    // This fixture queues the order on a paused map and clears it before the live phase.
                    var entropy = worker.psychicEntropy;
                    entropy.limitEntropyAmount = HskPsycastFixture.HeatLimitForOrder(entropy.limitEntropyAmount,
                        invisibility.CanCast, entropy.WouldOverflowEntropy(invisibility.def.EntropyGain));
                }
                if (Faction.OfEmpire is { } empire && DefDatabase<RoyalTitleDef>.GetNamedSilentFail("Acolyte") is { } title)
                {
                    var noble = SpawnPawn(map, hub + IntVec3.East, pawn => pawn.DevelopmentalStage.Adult() && pawn.royalty != null, created);
                    Track("noble", noble);
                    noble.royalty.SetTitle(empire, title, grantRewards: false, sendLetter: false);
                    noble.royalty.SetFavor(empire, 7, notifyOnFavorChanged: false);
                    var caller = SpawnPawn(map, hub + IntVec3.East * 2, pawn => pawn.DevelopmentalStage.Adult() && pawn.royalty != null, created);
                    Track("permit-caller", caller);
                    caller.royalty.SetTitle(empire, title, grantRewards: false, sendLetter: false);
                    foreach (var name in RoyalAidPermits)
                        if (DefDatabase<RoyalTitlePermitDef>.GetNamedSilentFail(name) is { } permit)
                            caller.royalty.AddPermit(permit, empire);
                }
                AddMonument("monument-build");
                AddMonument("monument-cancel");
            }
            if (ModsConfig.IdeologyActive && DefDatabase<AbilityDef>.GetNamedSilentFail("WorkDrive") is { } workDrive)
            {
                worker.abilities.GainAbility(workDrive);
                var recipient = SpawnPawn(map, hub + IntVec3.North, pawn => pawn.DevelopmentalStage.Adult() &&
                    (!ModsConfig.RoyaltyActive || pawn.GetStatValue(StatDefOf.PsychicSensitivity) > 0f), created);
                if (worker.Ideo != null) recipient.ideo?.SetIdeo(worker.Ideo);
                Track("recipient", recipient);
            }
            if (ModsConfig.IdeologyActive && StyledBlueprintDefinition() is { } styled)
            {
                foreach (var key in new[] { "style-first", "style-second", "style-control" })
                {
                    var site = FindBuildingSite(map, footprint, styled.ThingDef);
                    if (!site.Building.IsValid) break;
                    Track(key, GenConstruct.PlaceBlueprintForBuild(styled.ThingDef, site.Building, map, Rot4.North,
                        Faction.OfPlayer, GenStuff.DefaultStuffFor(styled.ThingDef), sendBPSpawnedSignal: false));
                }
            }
            if (ModsConfig.AnomalyActive)
            {
                AddThing("etching", "FloorEtching", hub + IntVec3.West);
                AddThing("sample", "GrayFleshSample", hub + IntVec3.South);
                if (AddThing("door", "GrayDoor", hub + new IntVec3(-2, 0, 1)) is Building_JammedDoor door)
                    door.jammed = true;
            }
            if (ModsConfig.RoyaltyActive)
                AddThing("neuroformer", "PsychicAmplifier", hub + new IntVec3(1, 0, -1));
        }
        PrepareTargetOrderFixtures(game, map, footprint, created);

        void AddMonument(string key)
        {
            var repeat = AvailableBuilding("Wall", "WallLog", "Sandbags", "Barricade", "SleepingSpot");
            var distinct = AvailableBuilding("Stool", "Campfire", "AnimalSleepingSpot", "TorchLamp", "SleepingSpot");
            if (DefDatabase<ThingDef>.GetNamedSilentFail("MonumentMarker") is not { } markerDef ||
                repeat == null || distinct == null || repeat == distinct) return;
            var cell = CandidateCells(map).FirstOrFallback(candidate =>
                footprint.TryReserve(new CellRect(candidate.x, candidate.z, 3, 3).Cells), IntVec3.Invalid);
            if (!cell.IsValid) return;
            var marker = (MonumentMarker)ThingMaker.MakeThing(markerDef);
            Track(key, marker);
            marker.sketch.AddThing(repeat, IntVec3.East, Rot4.North, GenStuff.DefaultStuffFor(repeat));
            marker.sketch.AddThing(repeat, new IntVec3(2, 0, 0), Rot4.North, GenStuff.DefaultStuffFor(repeat));
            marker.sketch.AddThing(distinct, IntVec3.North, Rot4.North, GenStuff.DefaultStuffFor(distinct));
            GenSpawn.Spawn(marker, cell, map);
        }

        ThingDef AvailableBuilding(params string[] names) => names.Select(DefDatabase<ThingDef>.GetNamedSilentFail)
            .FirstOrDefault(def => def != null && def.size.x == 1 && def.size.z <= 2 &&
                BuildCopyCommandUtility.FindAllowedDesignator(def) != null);

        Thing AddThing(string key, string name, IntVec3 cell)
        {
            if (DefDatabase<ThingDef>.GetNamedSilentFail(name) is not { } def) return null;
            var thing = ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
            Track(key, thing);
            GenSpawn.Spawn(thing, cell, map);
            thing.SetForbidden(false, false);
            return thing;
        }

        void Track(string key, Thing thing)
        {
            game.ExtraFixtures.Add("mp-device-advanced-" + key, thing);
            game.ExtraIds.Add(thing.thingIDNumber);
            if (thing is not Pawn) created.Add(thing);
        }
    }

    internal static readonly string[] RoyalAidPermits =
    {
        "SteelDrop", "CallLaborerTeam", "CallTransportShuttle", "CallMilitaryAidSmall", "CallOrbitalStrike",
    };

    internal static ThingDefStyle StyledBlueprintDefinition() => DefDatabase<StyleCategoryDef>.AllDefsListForReading
        .Where(category => category.thingDefStyles != null).SelectMany(category => category.thingDefStyles)
        .FirstOrDefault(style => style.StyleDef != null && style.ThingDef is { category: ThingCategory.Building, blueprintDef: not null } def &&
            def.size == new IntVec2(1, 1) && BuildCopyCommandUtility.FindAllowedDesignator(def) != null);
}
