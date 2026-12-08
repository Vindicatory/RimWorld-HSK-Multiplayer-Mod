using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Multiplayer.Client.AsyncTime;
using Multiplayer.Common;
using Multiplayer.Client.Desyncs;
using Multiplayer.Client.Patches;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace Multiplayer.Client;

internal sealed class HskFullGameplay
{
    internal static readonly string[] LiveNames =
        { "container-open-loot", "wreck-food-loot", "ce-turret-burst", "ce-turret-reload", "ce-rifle-magazine-refilled", "ce-melee-impact", SnapOutAttempt };
    private const string Burst = "ce-turret-burst";
    private const string Reload = "ce-turret-reload";
    private const string SnapOutAttempt = "snap-out-live-calm-attempt";
    private static readonly MethodInfo unloadCheck = AccessTools.TypeByName("PickUpAndHaul.PawnUnloadChecker") is { } type
        ? AccessTools.DeclaredMethod(type, "CheckIfPawnShouldUnloadInventory", new[] { typeof(Pawn), typeof(bool) })
        : null;

    private readonly Map map;
    private readonly Thing meal;
    private readonly Thing wreckMeal;
    private readonly Thing haulItem;
    private readonly IntVec3 stockpileCell;
    private readonly Pawn hauler;
    private readonly HashSet<string> reported = new();
    private readonly ThingComp ammo;
    private readonly MethodInfo attack;
    private readonly MethodInfo stopFire;
    private readonly MethodInfo reload;
    private readonly MethodInfo canReloadTurret;
    private readonly FieldInfo forcedTarget;
    private readonly FieldInfo holdFire;
    private readonly PropertyInfo magazine;
    private readonly int originalRounds;
    private readonly IntVec3 firingCell;
    private HskScenarioReplay replay;
    private MethodInfo expected;
    private object commandTarget;
    private IntVec3 shotCell = IntVec3.Invalid;
    private int nextShotSearch;
    private int roundsBeforeReload = -1;
    private string reloadJobExit;
    private readonly HskReloadWait reloadWait = new();
    private int nextReloadCheck;
    private TurretStage turretStage;

    private enum TurretStage { Burst, StopFire, Reload }

    internal Building Turret { get; }
    private Thing TurretAmmo { get; }
    internal Dictionary<string, Building> SwitchBuildings { get; } = new();
    internal Dictionary<string, Thing> ExtraFixtures { get; } = new();
    internal Zone_Stockpile FilterStockpile { get; set; }
    internal Zone_Stockpile PodStockpile { get; set; }
    internal TradeShip ScenarioTradeShip { get; set; }
    internal Pawn[] SplitCaravanPawns { get; set; }
    internal Pawn[] ActionCaravanPawns { get; set; }
    internal Thing ActionCaravanWeapon { get; set; }
    internal Thing[] ActionCaravanCargo { get; set; }
    internal Settlement ActionCaravanSettlement { get; set; }
    internal int? ActionCaravanGoodwill { get; set; }
    internal HskCommandScenarios.SettlementFixture SettlementTest { get; set; }
    internal IntVec3[] LetterCells { get; set; } = Array.Empty<IntVec3>();
    internal IntVec3 RoyalAidCell { get; set; } = IntVec3.Invalid;
    internal HskCommandScenarios.RoyalAidFixture RoyalAidTest { get; set; }
    internal HskCommandScenarios.ShuttleFixture ShuttleTest { get; set; }
    internal HskCommandScenarios.BestowingFixture BestowingTest { get; set; }
    internal Pawn RoyalCaravanPawn { get; set; }
    internal HskCommandScenarios.LaunchPadFixture LaunchPadTest { get; set; }
    internal Precept_Ritual FestivalTest { get; set; }
    internal string FestivalHostIdentity { get; set; }
    internal bool FestivalPeersAgree { get; set; }
    internal HskCommandScenarios.AgeReversalFixture AgeReversalTest { get; set; }
    internal Ideo ReformTest { get; set; }
    internal Ideo ReformDraft { get; set; }
    internal HskCommandScenarios.ChoiceLetterFixture ChoiceLetterTest { get; set; }
    internal Quest ScenarioQuest { get; set; }
    internal Dialog_NodeTree ScenarioDialog { get; set; }
    internal PersistentDialog ScenarioPersistentDialog { get; set; }
    internal Pawn ScenarioWorldPawn { get; set; }
    internal Pawn ScenarioBufferedPawn { get; set; }
    internal WorldObject ScenarioWorldObject { get; set; }
    internal HskQuicktestMenuTarget ScenarioMenuTarget { get; set; }
    internal HashSet<int> ScenarioPawnBufferIds { get; } = new();
    internal bool TestRitualAccepted { get; set; }
    internal RimWorld.Planet.Caravan TestCaravan { get; set; }
    internal HskMapEventProbe SnapOutAttemptProbe { get; set; }
    internal HashSet<(Pawn Pawn, MethodBase Method)> SnapOutDriverObservations { get; } = new();
    internal Dictionary<MethodBase, string> SnapOutCalmObservations { get; } = new();
    internal List<int> ExtraIds { get; } = new();
    internal Zone_Stockpile ColonyStockpile { get; set; }
    internal Zone_Growing FacilityGrowingZone { get; set; }
    internal IntVec3[] SeedPlantingCells { get; set; } = Array.Empty<IntVec3>();
    internal IReadOnlyList<HskCommandFixtures.FixtureGroundChange> GroundChanges { get; set; } = Array.Empty<HskCommandFixtures.FixtureGroundChange>();
    internal Bill_Production[] ColonyBills { get; set; }
    internal Hediff_Injury CeStabilizeInjury { get; set; }
    internal HashSet<int> IrrigationZones { get; } = new();
    internal Building Wreck { get; }
    internal Building_Casket Crate { get; }
    internal Pawn Operator { get; }
    internal Pawn Opener { get; }
    internal Pawn Salvager { get; }
    internal Pawn[] Formation { get; }
    internal Building MeleeTarget { get; }
    internal Pawn UnnaturalCorpseCopy { get; set; }
    private readonly int targetHitPoints;
    private readonly ThingComp rifleAmmo;
    internal bool RifleReloadOrdered;
    internal bool MeleeAttackOrdered;
    internal HskGateFixture Gate { get; }
    internal ThingWithComps Rifle { get; }
    internal ThingWithComps Knife { get; }
    internal ThingWithComps Platform { get; }
    internal HskHaulScenario Haul { get; }

    internal HskFullGameplay(Map map, Building turret, Building wreck, Building_Casket crate, Thing meal, Thing wreckMeal,
        Pawn hauler, Thing item, IntVec3 storage, Pawn operatorPawn, Pawn opener, Pawn salvager, Pawn[] formation,
        HskGateFixture gate, Building meleeTarget, IntVec3 firingCell, List<Thing> created)
    {
        this.map = map;
        this.meal = meal;
        this.wreckMeal = wreckMeal;
        this.hauler = hauler;
        this.firingCell = firingCell;
        haulItem = item;
        stockpileCell = storage;
        Turret = turret;
        Wreck = wreck;
        Crate = crate;
        Operator = operatorPawn;
        Opener = opener;
        Salvager = salvager;
        Formation = formation;
        // GetLoadout creates the pawn-owned list. Initialize it during synchronized fixture setup.
        var extended = AccessTools.TypeByName("CombatExtended.ExtendedLoadout.LoadoutMulti_Manager");
        if (extended != null)
        {
            var get = AccessTools.DeclaredMethod(extended, "GetLoadout", new[] { typeof(Pawn), typeof(bool) });
            foreach (var member in formation)
                get.Invoke(null, new object[] { member, false });
        }
        Gate = gate;
        MeleeTarget = meleeTarget;
        targetHitPoints = meleeTarget?.HitPoints ?? 0;
        Haul = HskHaulScenario.For(map, hauler, item, storage);
        var type = turret.GetType();
        attack = HskTurretCommandSync.ResolveControl(type, "OrderAttack", new[] { typeof(LocalTargetInfo) });
        stopFire = HskTurretCommandSync.ResolveControl(type, "ToggleHoldFire", Type.EmptyTypes);
        forcedTarget = AccessTools.Field(type, "forcedTarget");
        holdFire = AccessTools.Field(type, "holdFire");
        ammo = (ThingComp)AccessTools.Property(type, "CompAmmo").GetValue(turret);
        var ammoClass = ammo.GetType();
        magazine = AccessTools.Property(ammoClass, "CurMagCount");
        int magazineSize = (int)AccessTools.Property(ammoClass, "MagSize").GetValue(ammo);
        var definition = DefDatabase<ThingDef>.GetNamed("Ammo_145x114mm_FMJ");
        AccessTools.Method(ammoClass, "ResetAmmoCount", new[] { definition.GetType() }).Invoke(ammo, new object[] { definition });
        reload = HskTurretCommandSync.ResolveControl(ammoClass, "SyncedTryForceReload", Type.EmptyTypes);
        canReloadTurret = AccessTools.Method(ammoClass.Assembly.GetType("CombatExtended.CombatExtended.Jobs.Utils.JobGiverUtils_Reload", true),
            "CanReload", new[] { typeof(Pawn), typeof(Thing), typeof(bool), typeof(bool) });
        originalRounds = Rounds;
        var spare = ThingMaker.MakeThing(definition);
        spare.stackCount = Math.Min(definition.stackLimit, magazineSize);
        // CE's turret reload scanner searches reachable map stacks.
        created.Add(spare);
        TurretAmmo = GenSpawn.Spawn(spare, Operator.Position, map);
        TurretAmmo.SetForbidden(false, false);
        ThingWithComps MakeWeapon(ThingDef def) => (ThingWithComps)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
        Rifle = MakeWeapon(DefDatabase<ThingDef>.GetNamed("Gun_AssaultRifle"));
        formation[0].equipment.AddEquipment(Rifle);
        rifleAmmo = Patches.HskEquipmentSelection.Component(Rifle.AllComps, type.Assembly.GetType("CombatExtended.CompAmmoUser", true), Rifle.def.defName);
        AccessTools.Method(rifleAmmo.GetType(), "ResetAmmoCount", new[] { definition.GetType() }).Invoke(rifleAmmo, new object[] { null });
        Knife = MakeWeapon(DefDatabase<ThingDef>.GetNamed("MeleeWeapon_Knife"));
        formation[1].skills.GetSkill(SkillDefOf.Melee).Level = 18;
        if (!formation[1].inventory.innerContainer.TryAdd(Knife))
            throw new InvalidOperationException("Could not stock the melee test weapon.");
        var platformType = type.Assembly.GetType("CombatExtended.WeaponPlatformDef", true);
        var links = AccessTools.Field(platformType, "attachmentLinks");
        var platformDef = DefDatabase<ThingDef>.AllDefsListForReading.Where(platformType.IsInstanceOfType)
            .Where(def => links.GetValue(def) is System.Collections.IList { Count: > 0 })
            .OrderBy(def => def.defName, StringComparer.Ordinal).FirstOrDefault();
        if (platformDef != null)
        {
            Platform = MakeWeapon(platformDef);
            if (!formation[0].inventory.innerContainer.TryAdd(Platform))
                throw new InvalidOperationException("Could not stock the attachment test weapon.");
        }
    }

    private int Rounds => (int)magazine.GetValue(ammo);

    internal bool ReloadInProgress => turretStage == TurretStage.Reload && !reported.Contains(Reload) &&
        replay?.Tick >= 0 && Operator.CurJob is { def.defName: "ReloadTurret" } job && job.targetA.Thing == Turret &&
        Operator.jobs.curDriver is { } driver &&
        HskLiveCheckBudget.ActiveReloadToil(driver.ticksLeftThisToil, Operator.pather?.Moving == true);

    internal long ReloadDeadline(int elapsed)
    {
        var job = Operator.CurJob;
        var carried = Operator.carryTracker?.CarriedThing;
        if (turretStage != TurretStage.Reload || reported.Contains(Reload) || replay?.Tick is not >= 0 ||
            job?.def.defName != "ReloadTurret" || job.targetA.Thing != Turret || Operator.jobs.curDriver == null ||
            job.targetB.Thing is not { } ammoTarget || carried != null && carried != ammoTarget)
            return 0;
        bool carrying = carried != null;
        var destination = carrying ? Turret.InteractionCell : ammoTarget.PositionHeld;
        var path = Operator.pather;
        int nodes = path is { Moving: true } && path.Destination.Cell == destination ? path.curPath?.NodesLeftCount ?? 0 : 0;
        long travel = reloadWait.ObserveTravel(elapsed, job.loadID, carrying, nodes);
        return carrying && Operator.Position == Turret.InteractionCell && path?.Moving != true
            ? Math.Max(travel, reloadWait.Deadline(elapsed, job.loadID, Operator.jobs.curDriver.ticksLeftThisToil))
            : travel;
    }

    internal void RetireAutoloaderFixture(Map fixtureMap)
    {
        var ammoType = AccessTools.TypeByName("CombatExtended.CompAmmoUser");
        foreach (string key in new[] { "ce-autoloader", "ce-autoloader-turret" })
        {
            if (!ExtraFixtures.TryGetValue(key, out var original) ||
                fixtureMap.listerThings.AllThings.FirstOrDefault(item => item.thingIDNumber == original.thingIDNumber)
                    is not ThingWithComps building)
                continue;
            // Despawning the loader otherwise drops a loose stack and encourages a reload job on the old fixture.
            if (ammoType != null && building.AllComps.FirstOrDefault(ammoType.IsInstanceOfType) is { } ammo)
                AccessTools.Property(ammoType, "CurMagCount").SetValue(ammo, 0);
            building.Destroy(DestroyMode.Vanish);
        }
    }

    internal void ClearForRepeat(Map loadedMap)
    {
        // A join point reload replaces the objects, so resolve the fixture by its saved IDs.
        var ids = new HashSet<int>
        {
            hauler.thingIDNumber, Operator.thingIDNumber, Opener.thingIDNumber, Salvager.thingIDNumber,
            Turret.thingIDNumber, TurretAmmo.thingIDNumber, Wreck.thingIDNumber, Crate.thingIDNumber,
            meal.thingIDNumber, wreckMeal.thingIDNumber, haulItem.thingIDNumber,
        };
        if (MeleeTarget != null) ids.Add(MeleeTarget.thingIDNumber);
        ids.UnionWith(Formation.Select(pawn => pawn.thingIDNumber));
        ids.UnionWith(SwitchBuildings.Values.Select(building => building.thingIDNumber));
        ids.UnionWith(ExtraIds);
        RetireAutoloaderFixture(loadedMap);
        if (ActionCaravanPawns is { } oldCaravanPawns)
        {
            var caravanIds = oldCaravanPawns.Select(pawn => pawn.thingIDNumber).ToHashSet();
            HskCommandScenarios.RemoveFixtureCaravans(Find.WorldPawns.AllPawnsAliveOrDead
                .Where(pawn => caravanIds.Contains(pawn.thingIDNumber)).ToArray());
        }
        HskCommandScenarios.ClearCaravanSettlement(this);
        HskCommandScenarios.ClearSettlementFixture(this, loadedMap);
        HskCommandScenarios.ClearChoiceLetterFixture(this, loadedMap);
        HskCommandScenarios.ClearRoyalAidFixture(this, loadedMap);
        HskCommandScenarios.ClearShuttleFixture(this, loadedMap);
        HskCommandScenarios.ClearBestowingFixture(this, loadedMap);
        HskCommandScenarios.ClearRoyalCaravanFixture(this);
        HskCommandScenarios.ClearLaunchPadFixture(this, loadedMap);
        HskCommandScenarios.ClearFestivalFixture(this, loadedMap);
        HskCommandScenarios.ClearAgeReversalFixture(this, loadedMap);
        HskCommandScenarios.CancelTestShipCountdown(this);
        HskCommandScenarios.ClearReformFixture(this);
        foreach (var zone in loadedMap.zoneManager.AllZones.OfType<Zone_Growing>().Where(z => IrrigationZones.Contains(z.ID)).ToArray())
            zone.Delete();
        var retired = loadedMap.listerThings.AllThings.Where(thing => ids.Contains(thing.thingIDNumber))
            .OrderBy(thing => thing.thingIDNumber).ToArray();
        var contents = new List<Thing>();
        var heldPawns = HskFixtureCleanup.TrackedPassengers(retired.OfType<IThingHolder>(), holder =>
        {
            // Pawns can expose a carry tracker as a child holder without having a direct container.
            ThingOwnerUtility.GetAllThingsRecursively(holder, contents);
            return contents.OfType<Pawn>();
        }, pawn => pawn.thingIDNumber, ids);
        foreach (var pawn in heldPawns) pawn.Destroy(DestroyMode.Vanish);
        foreach (var pawn in retired.OfType<Pawn>())
        {
            StopFixtureJob(pawn);
            // A cooldown can retain its weapon verb even after the attack job has ended.
            pawn.stances?.CancelBusyStanceHard();
        }
        foreach (var thing in retired)
            HskCommandFixtures.DestroyFullFixture(thing);
        if (loadedMap.zoneManager.ZoneAt(stockpileCell) is Zone_Stockpile { label: HskHaulScenario.StockpileLabel } stockpile)
            stockpile.Delete();
        if (FilterStockpile != null)
            loadedMap.zoneManager.AllZones.FirstOrDefault(zone => zone.ID == FilterStockpile.ID)?.Delete();
        if (PodStockpile != null)
            loadedMap.zoneManager.AllZones.FirstOrDefault(zone => zone.ID == PodStockpile.ID)?.Delete();
        if (ColonyStockpile != null)
            loadedMap.zoneManager.AllZones.FirstOrDefault(zone => zone.ID == ColonyStockpile.ID)?.Delete();
        if (FacilityGrowingZone != null)
            loadedMap.zoneManager.AllZones.FirstOrDefault(zone => zone.ID == FacilityGrowingZone.ID)?.Delete();
        HskCommandFixtures.RestoreFixtureGround(loadedMap, GroundChanges);
    }

    internal static void StopFixtureJob(Pawn pawn)
    {
        if (pawn is not { Destroyed: false }) return;
        pawn.jobs?.StopAll();
        pawn.pather?.StopDead();
    }

    internal (string Status, string Evidence) CheckEmptyInventory()
    {
        if (unloadCheck == null)
            return ("SKIP", "pick-up-and-haul-unavailable");
        int before = Find.UniqueIDsManager.nextJobID;
        unloadCheck.Invoke(null, new object[] { hauler, false });
        int after = Find.UniqueIDsManager.nextJobID;
        return (before == after ? "PASS" : "FAIL", FormattableString.Invariant($"pawn={hauler.thingIDNumber}|ids={before},{after}"));
    }

    internal void Observe(ScheduledCommand command, MemberInfo entry, object target)
    {
        if (replay != null && expected.Equals(entry))
            replay.Observe(command.playerId, command.ticks, ReferenceEquals(commandTarget, target));
    }

    [HarmonyPatch(typeof(Pawn_JobTracker), "CleanupCurrentJob")]
    private static class ReloadJobExit
    {
        static void Prefix(Pawn_JobTracker __instance, JobCondition condition)
        {
            if (__instance.curJob is not { def.defName: "ReloadTurret" } job ||
                HskCommandScenarios.ActiveFixtures is not { } fixtures || __instance.pawn != fixtures.Operator ||
                job.targetA.Thing != fixtures.Turret || fixtures.turretStage != TurretStage.Reload)
                return;

            var source = job.targetB.Thing;
            fixtures.reloadJobExit = $"job={job.loadID},condition={condition},toil={__instance.curDriver?.CurToilIndex}," +
                $"ammo={source?.thingIDNumber},cell={source?.PositionHeld},stack={source?.stackCount},rounds={fixtures.Rounds}";
        }
    }

    internal bool Advance(int actor, bool timedOut, bool haulComplete, Action<string, string, string> report)
    {
        if (HskFullQuicktest.Active)
            foreach (string name in LiveNames)
                if (HskFullQuicktest.Retained.Contains(name))
                    reported.Add(name);
        if (!RifleReloadOrdered)
            Report("ce-rifle-magazine-refilled", "SKIP", "reload-order-unconfirmed", report);
        else if (!reported.Contains("ce-rifle-magazine-refilled"))
        {
            int loaded = (int)magazine.GetValue(rifleAmmo);
            if (loaded > 0 && loaded == (int)AccessTools.Property(rifleAmmo.GetType(), "MagSize").GetValue(rifleAmmo))
                Report("ce-rifle-magazine-refilled", "PASS", $"rifle={Rifle.thingIDNumber}|rounds={loaded}|tick={map.AsyncTime().mapTicks}|rng={map.AsyncTime().randState:X16}", report);
            else if (timedOut)
            {
                var shooter = Formation[0];
                Report("ce-rifle-magazine-refilled", "FAIL", $"reload-timeout:rifle={Rifle.thingIDNumber}|rounds={loaded}" +
                    $"|equipped={shooter.equipment?.Primary == Rifle}|downed={shooter.Downed}|job={shooter.CurJobDef?.defName ?? "none"}", report);
            }
        }
        if (!MeleeAttackOrdered)
            Report("ce-melee-impact", "SKIP", "melee-order-unconfirmed", report);
        else if (!reported.Contains("ce-melee-impact") && Formation[1].equipment.Primary == Knife &&
            Formation[1].Position.AdjacentTo8WayOrInside(MeleeTarget.PositionHeld) &&
            MeleeTarget.HitPoints < targetHitPoints && Formation[1].CurJob?.targetA.Thing == MeleeTarget)
            Report("ce-melee-impact", "PASS", $"knife={Knife.thingIDNumber}|target={MeleeTarget.thingIDNumber}|hp={MeleeTarget.HitPoints}|tick={map.AsyncTime().mapTicks}|rng={map.AsyncTime().randState:X16}", report);

        if (!Crate.HasAnyContents && meal.Spawned && meal.Map == map)
            Report("container-open-loot", "PASS", LootEvidence(new[] { meal }), report);
        else if (timedOut && !reported.Contains("container-open-loot"))
        {
            bool incapacitated = Opener.Downed || Opener.Dead;
            string cause = incapacitated ? "opener-incapacitated" : Crate.HasAnyContents ? "cargo-still-in-crate" : "released-cargo-unavailable";
            Report("container-open-loot", incapacitated ? "SKIP" : "FAIL", FormattableString.Invariant(
                $"{cause}|crate={Crate.thingIDNumber}|cargo={meal.thingIDNumber}|spawned={meal.Spawned}|destroyed={meal.Destroyed}|position={meal.PositionHeld}|job={Opener.CurJobDef?.defName ?? "none"}|toil={Opener.jobs.curDriver?.CurToilIndex}|marked={map.designationManager.DesignationOn(Crate, DesignationDefOf.Open) != null}"), report);
        }

        if (Wreck.Destroyed && !reported.Contains("wreck-food-loot"))
        {
            bool deployed = wreckMeal.Spawned && wreckMeal.Map == map;
            Report("wreck-food-loot", deployed ? "PASS" : "FAIL",
                deployed ? LootEvidence(new[] { wreckMeal }) : $"cargo-not-deployed:{wreckMeal.thingIDNumber}", report);
        }
        else if (timedOut && !reported.Contains("wreck-food-loot"))
        {
            bool incapacitated = Salvager.Downed || Salvager.Dead;
            bool marked = map.designationManager.DesignationOn(Wreck, DesignationDefOf.Deconstruct) != null;
            Report("wreck-food-loot", incapacitated ? "SKIP" : "FAIL",
                $"salvage-{(incapacitated ? "worker-incapacitated" : "not-completed")}|job={Salvager.CurJobDef?.defName ?? "none"}|designated={marked}|worker={Salvager.thingIDNumber}|wreck={Wreck.thingIDNumber}" +
                (incapacitated ? $"|health={string.Join(",", Salvager.health.hediffSet.hediffs.OrderByDescending(condition => condition.Severity).Take(4).Select(condition => condition.def.defName))}" : ""), report);
        }

        if (SnapOutAttemptProbe is not { } probe || ExtraFixtures.GetValueOrDefault("snap-out-pawn") is not Pawn subject)
            Report(SnapOutAttempt, "SKIP", "no-confirmed-calm-order", report);
        else if (ExtraFixtures.GetValueOrDefault("snap-out-counselor") is not Pawn counselor)
            Report(SnapOutAttempt, "SKIP", "counselor-unavailable", report);
        else if (!reported.Contains(SnapOutAttempt))
        {
            int? timestamp = subject.mindState?.lastAssignedInteractTime;
            var (result, reason) = probe.ObserveCalming(timestamp, counselor.Destroyed || counselor.Downed || counselor.Dead,
                timestamp.HasValue && (subject.Downed || subject.Dead), timestamp.HasValue && subject.InMentalState, timedOut);
            if (result != null)
            {
                string mental = timestamp.HasValue ? subject.MentalState?.def.defName : null;
                string observed = string.Join(",", SnapOutCalmObservations.OrderBy(pair => pair.Key.Name, StringComparer.Ordinal)
                    .Select(pair => $"{pair.Key.Name}:{pair.Value}"));
                Report(SnapOutAttempt, result,
                    $"{reason}|pawn={subject.thingIDNumber}|order-map-tick={probe.StartedAt}|attempt={timestamp}|mental={mental ?? "none"}|counselor={counselor.thingIDNumber}|counselor-job={counselor.CurJobDef?.defName ?? "none"}|rng={map.AsyncTime().randState:X16}|observed={observed}", report);
                if (result == "PASS" && HskFullQuicktest.Active)
                    HskFullQuicktest.RecordCoverage(SnapOutCalmObservations.Keys.ToDictionary(HskCommandScenarios.WireCommandId, _ => SnapOutAttempt));
            }
        }

        if (Operator.Downed || Operator.Dead)
        {
            string reason = $"operator-incapacitated:{Operator.thingIDNumber}|stage={turretStage}|job={Operator.CurJobDef?.defName ?? "none"}";
            Report(Burst, "SKIP", reason, report);
            Report(Reload, "SKIP", reason, report);
        }
        else if (actor >= 0 && haulComplete && HskLiveCheckBudget.CanObserveTurret(timedOut,
                     turretStage == TurretStage.Reload && replay != null))
        {
            try
            {
                AdvanceTurret(actor, report);
            }
            catch (Exception error)
            {
                Log.Error($"HSK live turret scenarios: {error}");
                if (reported.Contains(Burst))
                    Report(Reload, "FAIL", error.GetType().Name, report);
                else
                {
                    Report(Burst, "FAIL", error.GetType().Name, report);
                    Report(Reload, "SKIP", "burst-failed", report);
                }
            }
        }
        if (timedOut)
        {
            if (!reported.Contains(Reload))
            {
                bool burstCompleted = reported.Contains(Burst);
                string state = TurretTimeoutEvidence();
                bool unavailable = HskLiveCheckBudget.MissingFiringLane(!burstCompleted && turretStage == TurretStage.Burst,
                    firingCell.IsValid, nextShotSearch > 0, shotCell.IsValid, replay != null);
                Report(burstCompleted ? Reload : Burst, unavailable ? "SKIP" : "FAIL", state, report);
                if (!burstCompleted)
                    Report(Reload, "SKIP", unavailable ? "no-firing-lane" : "burst-failed", report);
            }
            End("live-test-timeout", "FAIL", report);
        }
        return reported.Count == LiveNames.Length;
    }

    private void AdvanceTurret(int actor, Action<string, string, string> report)
    {
        if (reported.Contains(Reload) || (replay == null && Turret.GetComp<CompMannable>()?.ManningPawn != Operator))
            return;

        if (turretStage == TurretStage.Burst)
        {
            if (replay == null)
            {
                if (TickPatch.Timer < nextShotSearch)
                    return;
                nextShotSearch = TickPatch.Timer + 30;
                var gun = AccessTools.Property(Turret.GetType(), "AttackVerb")?.GetValue(Turret) as Verb;
                if (gun == null)
                {
                    TurretBurstFailed("turret-attack-verb-unavailable", report);
                    return;
                }
                var origin = Turret.Position;
                int centerDistance = origin.DistanceToSquared(map.Center);
                var otherPawns = map.mapPawns.AllPawnsSpawned.Where(pawn => pawn != Operator).Select(pawn => pawn.Position).ToArray();
                float range = Math.Min(gun.EffectiveRange, GenRadial.MaxRadialPatternRadius - 1f);
                shotCell = HskFixtureFootprint<IntVec3>.BurstTargets(GenRadial.RadialCellsAround(Turret.Position, range, false),
                        cell => cell.DistanceToSquared(origin), cell => cell.DistanceToSquared(map.Center) > centerDistance)
                    .Prepend(firingCell).Distinct()
                    .FirstOrFallback(cell => cell.IsValid && cell.InBounds(map) &&
                        cell.GetThingList(map).All(thing => thing is Plant or Filth) && gun.CanHitTarget(cell) &&
                        !GenSight.PointsOnLineOfSight(origin, cell).Any(point =>
                            otherPawns.Any(pawnCell => pawnCell.DistanceToSquared(point) <= 9)), IntVec3.Invalid);
                if (!shotCell.IsValid)
                    return;
                Start(actor, Turret, attack, () => attack.Invoke(Turret, new object[] { new LocalTargetInfo(shotCell) }));
                return;
            }

            string result = replay.Result(TickPatch.Timer);
            if (result == null)
                return;
            if (result != "replayed" || forcedTarget.GetValue(Turret) is not LocalTargetInfo target || target.Cell != shotCell)
            {
                TurretBurstFailed(result == "replayed" ? "wrong-turret-target" : result, report);
                return;
            }
            if (originalRounds - Rounds < 2)
                return;

            Report(Burst, "PASS", TurretEvidence(replay.Tick), report);
            turretStage = TurretStage.StopFire;
            replay = null;
            return;
        }

        if (turretStage == TurretStage.StopFire)
        {
            if (replay == null)
            {
                Start(actor, Turret, stopFire, () => stopFire.Invoke(Turret, null));
                return;
            }
            string result = replay.Result(TickPatch.Timer);
            if (result == null)
                return;
            if (result != "replayed" || holdFire.GetValue(Turret) is not true ||
                forcedTarget.GetValue(Turret) is LocalTargetInfo { IsValid: true })
                Report(Reload, "FAIL", result == "replayed" ? "hold-fire-did-not-clear-target" : $"hold-fire:{result}", report);
            else
            {
                turretStage = TurretStage.Reload;
                replay = null;
            }
            return;
        }

        if (replay == null)
        {
            if (TickPatch.Timer < nextReloadCheck)
                return;
            nextReloadCheck = TickPatch.Timer + 30;
            if (AccessTools.Property(Turret.GetType(), "AttackVerb").GetValue(Turret) is Verb { Bursting: true } ||
                canReloadTurret.Invoke(null, new object[] { Operator, Turret, false, false }) is not true)
                return;
            roundsBeforeReload = Rounds;
            Start(actor, ammo, reload, () => ammo.CompGetGizmosExtra().OfType<Command_Action>()
                .FirstOrDefault(gizmo => !gizmo.Disabled && gizmo.action?.Method.Equals(reload) == true)?.action?.Invoke());
            return;
        }
        string outcome = replay.Result(TickPatch.Timer);
        if (outcome != null && outcome != "replayed")
            Report(Reload, "FAIL", outcome, report);
        else if (outcome == "replayed" && Rounds > roundsBeforeReload)
        {
            Report(Reload, "PASS", TurretEvidence(replay.Tick), report);
            if (HskFullQuicktest.Active)
                HskFullQuicktest.RecordCoverage(new() { [HskCommandScenarios.WireCommandId(reload)] = Reload });
        }
    }

    private void TurretBurstFailed(string evidence, Action<string, string, string> report)
    {
        bool retainedBurst = reported.Contains(Burst);
        Report(Burst, "FAIL", evidence, report);
        Report(Reload, retainedBurst ? "FAIL" : "SKIP", $"burst-failed:{evidence}", report);
    }

    private void Start(int actor, object target, MethodInfo entry, Action dispatch)
    {
        if (entry == null || !Sync.methodBaseToInternalId.ContainsKey(entry))
            throw new InvalidOperationException($"Missing synchronized turret control for {turretStage}.");
        expected = entry;
        commandTarget = target;
        replay = new HskScenarioReplay(TickPatch.Timer, actor);
        if (Multiplayer.session.playerId == actor)
            OnMainThread.Enqueue(() =>
            {
                if (Multiplayer.ShouldSync && Multiplayer.session?.desynced == false && Find.CurrentMap == map)
                    dispatch();
            });
    }

    internal void End(string reason, string status, Action<string, string, string> report)
    {
        foreach (var name in LiveNames)
            Report(name, status, reason, report);
    }

    internal void SkipLive(string name, string reason, Action<string, string, string> report) =>
        Report(name, "SKIP", reason, report);

    internal string FixtureRole(Pawn pawn) =>
        pawn == hauler ? "hauler" : pawn == Operator ? "turret-operator" : pawn == Salvager ? "salvager" :
        pawn == Opener ? "container-opener" : pawn == ExtraFixtures.GetValueOrDefault("snap-out-counselor") ? "counselor" :
        pawn == ExtraFixtures.GetValueOrDefault("snap-out-pawn") ? "calming-subject" : null;

    private void Report(string name, string status, string evidence, Action<string, string, string> report)
    {
        if (reported.Add(name))
            report(name, status, evidence);
    }

    private string LootEvidence(IEnumerable<Thing> things) => LoadTickReport.Hash(things.OrderBy(thing => thing.thingIDNumber)
        .Select(thing => FormattableString.Invariant($"{thing.thingIDNumber}|{thing.def.defName}|{thing.stackCount}|{string.Join(",",
            thing.TryGetComp<CompIngredients>()?.ingredients.Select(def => def.defName) ?? Enumerable.Empty<string>())}|{map.AsyncTime().randState:X16}")));

    private string TurretEvidence(int replayTick) => FormattableString.Invariant(
        $"turret={Turret.thingIDNumber}|replay={replayTick}|map-tick={map.AsyncTime().mapTicks}|rounds={Rounds}|target={shotCell.x},{shotCell.z}|rng={map.AsyncTime().randState:X16}|ids={Find.UniqueIDsManager.nextThingID},{Find.UniqueIDsManager.nextJobID}");

    private string TurretTimeoutEvidence()
    {
        var gunner = Turret.GetComp<CompMannable>()?.ManningPawn;
        string command = replay == null ? "not-queued" : replay.Result(TickPatch.Timer) ?? "pending";
        string reason = turretStage == TurretStage.Burst && nextShotSearch > 0 && !shotCell.IsValid
            ? "no-clear-turret-target"
            : turretStage == TurretStage.Reload && replay == null ? "reload-not-eligible" : "live-test-timeout";
        var job = Operator.CurJob;
        var driver = Operator.jobs.curDriver;
        string stock = $"|fixture-ammo={TurretAmmo.thingIDNumber}@{TurretAmmo.PositionHeld}|last-reload-exit={reloadJobExit ?? "none-observed"}";
        return FormattableString.Invariant(
            $"{reason}|stage={turretStage}|turret={Turret.thingIDNumber}|gunner={gunner?.thingIDNumber ?? -1}|operator={Operator.thingIDNumber}|operator-job={job?.def?.defName ?? "none"}|command={command}|replay={replay?.Tick ?? -1}|rounds={Rounds}|map-ammo={TurretAmmo.Spawned}|map-tick={map.AsyncTime().mapTicks}|turret-cell={Turret.Position}|firing-cell={firingCell}|operator-cell={Operator.Position}|interaction-cell={Turret.InteractionCell}|toil={driver?.CurToilIndex ?? -1}/{driver?.ticksLeftThisToil ?? -1}|ammo-target={job?.targetB.Thing?.thingIDNumber ?? -1}|carried={Operator.carryTracker?.CarriedThing?.thingIDNumber ?? -1}|moving={Operator.pather?.Moving == true}") + stock;
    }
}
