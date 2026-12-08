using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections;
using HarmonyLib;
using Multiplayer.API;
using Multiplayer.Client.Util;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    internal sealed class RoyalAidFixture
    {
        internal readonly HashSet<Pawn> Pawns;
        internal readonly HashSet<Lord> Lords;
        internal readonly HashSet<Quest> Quests = Find.QuestManager.QuestsListForReading.ToHashSet();
        internal readonly HashSet<TransportShip> Ships = Find.TransportShipManager.AllTransportShips.ToHashSet();
        internal readonly HashSet<Thing> Things;
        internal readonly HashSet<Letter> Letters = Find.LetterStack.LettersListForReading.ToHashSet();
        internal readonly int LastAidRequest = Faction.OfEmpire.lastMilitaryAidRequestTick;
        private readonly int firstNewThingId = Find.UniqueIDsManager.nextThingID;

        internal RoyalAidFixture(Map map)
        {
            Things = map.listerThings.AllThings.Where(thing => thing is Skyfaller or Bombardment).ToHashSet();
            Pawns = map.mapPawns.AllPawnsSpawned.ToHashSet();
            Lords = map.lordManager.lords.ToHashSet();
        }

        internal IEnumerable<Quest> LaborQuests => Find.QuestManager.QuestsListForReading.Where(quest =>
            quest.root == QuestScriptDefOf.Permit_CallLaborers && !Quests.Contains(quest));
        internal Pawn[] NewLaborers() => HskFixtureCleanup.NewQuestPawns(LaborQuests.SelectMany(quest =>
            quest.PartsListForReading.OfType<QuestPart_Leave>().Where(part => part.leaveOnCleanup)
                .SelectMany(part => part.pawns)), pawn => pawn.thingIDNumber, firstNewThingId);
        internal IEnumerable<TransportShip> PermitShips => Find.TransportShipManager.AllTransportShips.Where(ship =>
            ship.ShuttleComp?.permitShuttle == true && !Ships.Contains(ship));
        internal IEnumerable<Pawn> AidPawns(Map map) => map.mapPawns.AllPawnsSpawned.Where(pawn =>
            pawn.Faction == Faction.OfEmpire && !Pawns.Contains(pawn));
        internal IEnumerable<Thing> Arrivals(Map map, IntVec3 cell) => map.listerThings.AllThings.Where(thing =>
            thing.Position.InHorDistOf(cell, 5f) && (thing is Skyfaller or Bombardment) && !Things.Contains(thing));
        internal IEnumerable<DropPodIncoming> AidPods(Map map) => map.listerThings.AllThings.OfType<DropPodIncoming>()
            .Where(pod => !Things.Contains(pod) && pod.Contents.innerContainer.OfType<Pawn>().Any(pawn => pawn.Faction == Faction.OfEmpire));
    }

    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void SetRoyalAidFixture(bool open)
    {
        if (!Multiplayer.ExecutingCmds || !HskFullQuicktest.Active || ActiveFixtures is not { } fixtures ||
            Multiplayer.MapContext is not { } map) return;
        if (open) fixtures.RoyalAidTest ??= new RoyalAidFixture(map);
        else ClearRoyalAidFixture(fixtures, map);
    }

    internal static void ClearRoyalAidFixture(HskFullGameplay fixtures, Map map)
    {
        if (fixtures.RoyalAidTest is not { } state) return;
        // The shuttle may still hold the workers when the permit quest is removed.
        var laborers = state.NewLaborers();
        foreach (var quest in state.LaborQuests.ToArray())
        {
            quest.CleanupQuestParts();
            Find.QuestManager.Remove(quest);
        }
        foreach (var ship in state.PermitShips.ToArray()) ship.Dispose();
        foreach (var lord in map.lordManager.lords.Where(lord => lord.faction == Faction.OfEmpire && !state.Lords.Contains(lord)).ToArray())
            map.lordManager.RemoveLord(lord);
        foreach (var pawn in state.AidPawns(map).ToArray()) pawn.Destroy(DestroyMode.Vanish);
        foreach (var thing in state.Arrivals(map, fixtures.RoyalAidCell).Concat(state.AidPods(map)).Distinct().ToArray())
            thing.Destroy(DestroyMode.Vanish);
        foreach (var letter in Find.LetterStack.LettersListForReading.Where(letter => !state.Letters.Contains(letter)).ToArray())
        {
            Find.LetterStack.RemoveLetter(letter);
            Find.Archive.ArchivablesListForReading.Remove(letter);
        }
        Faction.OfEmpire.lastMilitaryAidRequestTick = state.LastAidRequest;
        foreach (var pawn in laborers)
            RetirePermitLaborer(pawn);
        fixtures.RoyalAidTest = null;
    }

    private static IEnumerable<IDictionary> PawnSaveTables()
    {
        foreach (var (typeName, fieldName) in new[] { ("WorkTab.PriorityManager", "priorities"),
                     ("TechAdvancing.MapCompSaveHandler", "ColonyPeople") })
            if (AccessTools.TypeByName(typeName) is { } type &&
                AccessTools.Field(type, fieldName)?.GetValue(null) is IDictionary table)
                yield return table;
    }

    private static void RetirePermitLaborer(Pawn pawn)
    {
        pawn.holdingOwner?.Remove(pawn);
        if (!pawn.Destroyed) pawn.Destroy(DestroyMode.Vanish);
        foreach (var table in PawnSaveTables()) table.Remove(pawn);
    }

    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void SetRoyalCaravanFixture(RoyalTitlePermitDef permit)
    {
        if (!Multiplayer.ExecutingCmds || !HskFullQuicktest.Active || ActiveFixtures is not { } fixtures ||
            Multiplayer.MapContext is not { } map) return;
        if (permit == null)
        {
            ClearRoyalCaravanFixture(fixtures);
            return;
        }
        if (fixtures.RoyalCaravanPawn != null) return;
        var pawn = fixtures.RoyalCaravanPawn = GenerateWorldFixturePawn();
        var faction = Faction.OfEmpire;
        pawn.royalty.SetTitle(faction, permit.minTitle, grantRewards: false, sendLetter: false);
        pawn.royalty.AddPermit(permit, faction);
        pawn.royalty.SetFavor(faction, permit.royalAid.favorCost + 2, notifyOnFavorChanged: false);
        AddFixtureStock(pawn.inventory.innerContainer, ThingDefOf.Silver, 11);
        CaravanMaker.MakeCaravan(new[] { pawn }, Faction.OfPlayer, map.Tile, addToWorldPawnsIfNotAlready: true);
    }

    internal static void ClearRoyalCaravanFixture(HskFullGameplay fixtures)
    {
        if (fixtures.RoyalCaravanPawn is not { } pawn) return;
        foreach (var shuttle in Find.WorldObjects.AllWorldObjects.OfType<TravelingTransportPods>()
            .Where(shuttle => shuttle.def == WorldObjectDefOf.TravelingShuttle && shuttle.ContainsPawn(pawn)).ToArray())
        {
            foreach (var pod in shuttle.pods) pod.innerContainer.ClearAndDestroyContents();
            shuttle.Destroy();
        }
        RemoveFixtureCaravans(new[] { pawn });
        fixtures.RoyalCaravanPawn = null;
    }

    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> RoyalAidCases()
        {
            yield return ("mp-permit-supply-drop", run => run.TargetRoyalAid("SteelDrop", typeof(RoyalTitlePermitWorker_DropResources)));
            yield return ("mp-permit-laborers", run => run.TargetRoyalAid("CallLaborerTeam", typeof(RoyalTitlePermitWorker_CallLaborers)));
            yield return ("mp-permit-request-shuttle", run => run.TargetRoyalAid("CallTransportShuttle", typeof(RoyalTitlePermitWorker_CallShuttle)));
            yield return ("mp-permit-military-aid", run => run.TargetRoyalAid("CallMilitaryAidSmall", typeof(RoyalTitlePermitWorker_CallAid)));
            yield return ("mp-permit-orbital-strike", run => run.TargetRoyalAid("CallOrbitalStrike", typeof(RoyalTitlePermitWorker_OrbitalStrike)));
            yield return ("mp-permit-supply-caravan", run => run.CaravanPermit(shuttle: false));
            yield return ("mp-permit-shuttle-for-caravan", run => run.CaravanPermit(shuttle: true));
        }

        private Prepared CaravanPermit(bool shuttle)
        {
            int destination = FindUnoccupiedNeighbor(map);
            if (!ModsConfig.RoyaltyActive || fixtures.RoyalCaravanPawn != null || Faction.OfEmpire is not { } empire ||
                DefDatabase<RoyalTitlePermitDef>.GetNamedSilentFail(shuttle ? "CallTransportShuttle" : "SteelDrop") is not { } def ||
                (shuttle && destination < 0)) return Prepared.Skip("no-royal-caravan-permit-or-destination");
            var setup = Command(typeof(HskCommandScenarios), nameof(SetRoyalCaravanFixture));
            Pawn Pawn() => fixtures.RoyalCaravanPawn;
            Caravan caravan = null;
            bool Charged() => Pawn().royalty.GetFavor(empire) == 2 && Pawn().royalty.GetPermit(def, empire).OnCooldown;
            colonyCleanup.Add((() => Pawn() != null, () => ClearRoyalCaravanFixture(fixtures)));
            var steps = new Queue<Step>();
            steps.Enqueue(InvokeStep(0, null, setup, () => new object[] { def },
                () => ((caravan = Pawn()?.GetCaravan()) != null && caravan.PawnsListForReading.SequenceEqual(new[] { Pawn() })).ToString(), "True"));
            if (shuttle)
            {
                var entry = MpMethodUtil.GetLocalFunc(typeof(RoyalTitlePermitWorker_CallShuttle), "CallShuttleToCaravan", localFunc: "Launch");
                RequireRegistration(entry);
                steps.Enqueue(new Step(players[1], null, entry, () => () => entry.Invoke(CallbackTarget(entry.DeclaringType,
                    ("caravan", caravan), ("caller", Pawn()), ("<>4__this", def.Worker), ("faction", empire), ("free", false),
                    ("maxLaunchDistance", TransportShipDefOf.Ship_Shuttle.maxLaunchDistance), ("caravanTile", caravan.Tile)),
                    new object[] { destination, new TransportPodsArrivalAction_FormCaravan() }),
                    () => (Charged() && !caravan.Spawned && Find.WorldObjects.AllWorldObjects.OfType<TravelingTransportPods>().Any(travel =>
                        travel.def == WorldObjectDefOf.TravelingShuttle && travel.destinationTile == destination && travel.ContainsPawn(Pawn()) &&
                        travel.arrivalAction is TransportPodsArrivalAction_FormCaravan && travel.pods.Any(pod =>
                            pod.innerContainer.Any(thing => thing.def == ThingDefOf.Silver && thing.stackCount == 11)))).ToString(), "True",
                    TargetMatches: value => value?.GetType() == entry.DeclaringType));
            }
            else
            {
                var entry = Command(typeof(RoyalTitlePermitWorker_DropResources), "CallResourcesToCaravan");
                steps.Enqueue(InvokeStep(1, def.Worker, entry, () => new object[] { Pawn(), empire, false },
                    () => (Charged() && Pawn().GetCaravan() == caravan && def.royalAid.itemsToDrop.All(item =>
                        CaravanInventoryUtility.AllInventoryItems(caravan).Where(thing => thing.def == item.thingDef)
                            .Sum(thing => thing.stackCount) == item.count)).ToString(), "True"));
            }
            steps.Enqueue(InvokeStep(0, null, setup, () => new object[] { null }, () => (Pawn() == null).ToString(), "True"));
            return new Prepared(steps, -1);
        }

        private Prepared TargetRoyalAid(string name, Type workerType)
        {
            if (AdvancedFixture("permit-caller") is not Pawn { Spawned: true } caller || Faction.OfEmpire is not { } empire ||
                DefDatabase<RoyalTitlePermitDef>.GetNamedSilentFail(name) is not { Worker: RoyalTitlePermitWorker_Targeted worker } def ||
                worker.GetType() != workerType || caller.royalty.GetPermit(def, empire) is not { } permit || permit.OnCooldown ||
                !fixtures.RoyalAidCell.IsValid || fixtures.RoyalAidTest != null)
                return Prepared.Skip("no-targeted-permit-fixture-" + name);
            var cell = fixtures.RoyalAidCell;
            var entry = Command(workerType, nameof(ITargetingSource.OrderForceTarget));
            var setup = Command(typeof(HskCommandScenarios), nameof(SetRoyalAidFixture));
            var lastUse = permit.LastUsedTick;
            colonyCleanup.Add((() => fixtures.RoyalAidTest != null, () => ClearRoyalAidFixture(fixtures, map)));

            Pawn[] laborers = Array.Empty<Pawn>();
            bool EffectObserved()
            {
                var state = fixtures.RoyalAidTest;
                return worker switch
                {
                    RoyalTitlePermitWorker_DropResources => state.Arrivals(map, cell).OfType<DropPodIncoming>().Any(pod =>
                        pod.Position == cell && def.royalAid.itemsToDrop.All(item =>
                            pod.Contents.innerContainer.Where(thing => thing.def == item.thingDef).Sum(thing => thing.stackCount) == item.count)),
                    RoyalTitlePermitWorker_CallLaborers => state.LaborQuests.Count() == 1 && (laborers = state.NewLaborers()).Length > 0,
                    RoyalTitlePermitWorker_CallShuttle => state.PermitShips.SingleOrDefault() is { } ship && ship.ShuttleComp.acceptChildren,
                    RoyalTitlePermitWorker_CallAid => state.AidPawns(map).Any() || state.AidPods(map).Any(),
                    RoyalTitlePermitWorker_OrbitalStrike => state.Arrivals(map, cell).OfType<Bombardment>().Any(effect =>
                        effect.Position == cell && effect.instigator == caller && effect.explosionCount == def.royalAid.explosionCount),
                    _ => false,
                };
            }

            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(0, null, setup, () => new object[] { true }, () => (fixtures.RoyalAidTest != null).ToString(), "True"),
                new Step(players[1], worker, entry, () => () =>
                {
                    worker.caller = caller;
                    worker.map = map;
                    worker.free = true;
                    switch (worker)
                    {
                        case RoyalTitlePermitWorker_DropResources drop: drop.faction = empire; break;
                        case RoyalTitlePermitWorker_CallLaborers labor: labor.calledFaction = empire; break;
                        case RoyalTitlePermitWorker_CallShuttle shuttle: shuttle.calledFaction = empire; break;
                        case RoyalTitlePermitWorker_CallAid aid: aid.calledFaction = empire; aid.biocodeChance = 1f; break;
                        case RoyalTitlePermitWorker_OrbitalStrike strike: strike.faction = empire; break;
                    }
                    worker.OrderForceTarget(new LocalTargetInfo(cell));
                }, () => (permit.LastUsedTick != lastUse && EffectObserved()).ToString(), "True"),
                InvokeStep(0, null, setup, () => new object[] { false }, () => (fixtures.RoyalAidTest == null &&
                    laborers.All(pawn => pawn.Destroyed && pawn.holdingOwner == null && !PawnSaveTables().Any(table => table.Contains(pawn)))).ToString(), "True"),
            }), caller.thingIDNumber);
        }
    }
}
