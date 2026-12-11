using HskLab.RngAudit;
using NUnit.Framework;

namespace HskLab.Tests;

[TestFixture]
public class DeterminismAuditTests
{
    [Test]
    public void FlagsStaticPawnReferenceIndexesWhoseValuesAreDeepSaved()
    {
        var finding = findings.Single(row => row.Method.EndsWith("PawnWorkCheckpoint.ExposeData") &&
            row.Category == "Checkpoint serialization");
        Assert.That(finding.Evidence, Does.Contain("trackers").And.Contain("pawn reference keys"));
    }

    private IReadOnlyList<DeterminismFinding> findings = null!;

    [OneTimeSetUp]
    public void ScanFixture() => findings = AssemblyAudit.ScanDeterminism(typeof(AuditFixtures.CacheFixture).Assembly.Location);

    [Test]
    public void FlagsConcreteOrdersThatNeedConstructorArguments()
    {
        var rows = findings.Where(row => row.Category == "Command reconstruction").ToArray();
        Assert.That(rows.Any(row => row.Method.Contains("CategoryItem.")), Is.True);
        Assert.That(rows.Any(row => row.Method.Contains("SimpleOrder.") || row.Method.Contains("AbstractOrder.")
            || row.Method.Contains("Designator_Build.")), Is.False);
    }

    [Test]
    public void ConnectsSyncParametersToGlobalLookupAndPersonalOwner()
    {
        var rows = findings.Where(row => row.Category == "Command ownership").ToArray();
        Assert.That(rows.Single(row => row.Method.EndsWith("GearCommands.Equip")).Evidence,
            Does.Contain("GearCommands.GetById").And.Contain("PersonalGear.get_Personal"));
        Assert.That(rows.Any(row => row.Method.EndsWith("GearCommands.Inspect")), Is.False);
    }

    [Test]
    public void FollowsVisualValuesThroughHelpersToSharedWrites()
    {
        var rows = findings.Where(row => row.Category == "Visual simulation input").ToArray();
        Assert.That(rows.Single(row => row.Method.EndsWith("VisualShooter.Fire")).Evidence,
            Does.Contain("VisualShooter.Drop").And.Contain("TryMakeFilth"));
        Assert.That(rows.Any(row => row.Method.EndsWith("VisualShooter.DrawThenSimulate")), Is.False);
    }

    [Test]
    public void FlagsUnparseableLordToilValuesAndAcceptsEncodedReferences()
    {
        var rows = findings.Where(row => row.Method.EndsWith("RaidCheckpoint.ExposeData") &&
            row.Category == "Checkpoint serialization").ToArray();
        Assert.That(rows.Length, Is.EqualTo(1));
        Assert.That(rows[0].Evidence, Does.Contain("broken"));
    }

    [Test]
    public void FindsABranchReadingALocalCacheWithoutAnyRandomCalls()
    {
        var finding = findings.Single(row => row.Method.EndsWith("CacheFixture.ForbiddenPrefix", StringComparison.Ordinal));
        Assert.That(finding.Category, Is.EqualTo("Local cache"));
        Assert.That(finding.Evidence, Does.Contain("static field AuditFixtures.CacheFixture.cachedResults"));
        Assert.That(findings.Any(row => row.Method.EndsWith("CacheFixture.ReadLiveState", StringComparison.Ordinal)), Is.False);
    }

    [Test]
    public void FindsCommandsThatReadAListRebuiltByDrawing()
    {
        var rows = findings.Where(row => row.Category == "Drawing scratch state").ToArray();
        Assert.That(rows.Single(row => row.Method.EndsWith("RitualRoleWidgetFixture.TryAssignAnyRole")).Evidence,
            Does.Contain("rolesGroupedTmp").And.Contain("DrawPawnList"));
        Assert.That(rows.Any(row => row.Method.EndsWith("RitualRoleWidgetFixture.PickAfterRebuilding")), Is.False);
    }

    [Test]
    public void FlagsLocalFrameReadsInPawnDecisionsAndSkipsPlainDrawing()
    {
        var rows = findings.Where(row => row.Category == "Local simulation input").ToArray();
        Assert.That(rows.Single(row => row.Method.EndsWith("JobInputFixture.OpportunisticHaul")).Evidence,
            Does.Contain("Verse.RealTime.frameCount"));
        Assert.That(rows.Any(row => row.Method.EndsWith("JobInputFixture.DrawFrameLabel")), Is.False);
    }

    [Test]
    public void FindsEarlyExitWithAnUnusedJobAndSkipsAllocationAfterTheGuard()
    {
        var finding = findings.Single(row => row.Method.EndsWith("JobFixture.SpeculativeUnload", StringComparison.Ordinal));
        Assert.That(finding.Category, Is.EqualTo("Shared ID"));
        Assert.That(finding.Evidence, Does.Contain("Verse.JobMaker.MakeJob"));
        Assert.That(finding.Evidence, Does.Contain("a normal exit"));
        Assert.That(findings.Any(row => row.Method.EndsWith("JobFixture.AllocateAfterGuard", StringComparison.Ordinal)), Is.False);
    }

    [Test]
    public void FindsDiscardedDirectIdAndAllowsReturnOfTheAllocatedValue()
    {
        var finding = findings.Single(row => row.Method.EndsWith("JobFixture.ConsumeIdWithoutUsingIt", StringComparison.Ordinal));
        Assert.That(finding.Evidence, Does.Contain("RimWorld.UniqueIDsManager.GetNextJobID result discarded"));
        Assert.That(findings.Any(row => row.Method.EndsWith("JobFixture.ReturnId", StringComparison.Ordinal)), Is.False);
    }

    [Test]
    public void FlagsANonScanJobUsedOnlyToProbeEligibility()
    {
        var finding = findings.Single(row => row.Method.EndsWith("JobFixture.ProbeWorkGiver", StringComparison.Ordinal));
        Assert.That(finding.Category, Is.EqualTo("Shared ID"));
        Assert.That(finding.Evidence, Does.Contain("NonScanJob").And.Contain("used only as a null check"));
        Assert.That(findings.Any(row => row.Method.EndsWith("JobFixture.ChooseNonScanWork", StringComparison.Ordinal)), Is.False);
    }

    [Test]
    public void DetectsGameplayWritesFromGizmoDelegatesAndSkipsDrawingAndSyncedWrappers()
    {
        var finding = findings.Single(row => row.Method.EndsWith("FixtureTurret.ToggleLocally", StringComparison.Ordinal));
        Assert.That(finding.Category, Is.EqualTo("Command sync"));
        Assert.That(finding.Status, Is.EqualTo("Review"));
        Assert.That(finding.Evidence, Does.Contain("GetGizmos"));
        Assert.That(finding.Evidence, Does.Contain("writes AuditFixtures.FixtureTurret.target"));
        Assert.That(findings.Any(row => row.Method.EndsWith(".DrawOnly", StringComparison.Ordinal)), Is.False);
        Assert.That(findings.Any(row => row.Method.EndsWith(".SendRegisteredCommand", StringComparison.Ordinal)), Is.False);
    }

    [Test]
    public void FindsSavedStateChangesBehindDialogCallbacksAndSkipsUnsavedPreview()
    {
        var clear = findings.Single(row => row.Evidence.Contains("clears saved collection AuditFixtures.SavedWeaponProfile.attachments", StringComparison.Ordinal));
        var mode = findings.Single(row => row.Method.EndsWith("SavedWeaponProfile.SetMode", StringComparison.Ordinal));
        Assert.That(clear.Evidence, Does.Contain("UI callback from AuditFixtures.WeaponProfileDialog.DrawSlot"));
        Assert.That(clear.Status, Is.EqualTo("Review"));
        Assert.That(mode.Evidence, Does.Contain("writes saved field AuditFixtures.SavedWeaponProfile.fireMode"));
        Assert.That(findings.Any(row => row.Method.EndsWith("SavedWeaponProfile.ClearPreview", StringComparison.Ordinal)), Is.False);
    }

    [Test]
    public void DistinguishesForeignAndApiAttributesFromResolvedRegistrations()
    {
        var foreign = findings.Single(row => row.Method.EndsWith("FixtureTurret.OrderAttack", StringComparison.Ordinal));
        var registered = findings.Single(row => row.Method.EndsWith("FixtureTurret.RegisteredAttack", StringComparison.Ordinal));
        var api = findings.Single(row => row.Method.EndsWith("FixtureTurret.ApiOnlyAttack", StringComparison.Ordinal));
        var mint = findings.Single(row => row.Method.EndsWith("MintPlantFixture.SetPlant", StringComparison.Ordinal));

        Assert.That(foreign.Status, Is.EqualTo("Review"));
        Assert.That(foreign.Evidence, Does.Contain("mod-specific sync attribute"));
        Assert.That(registered.Status, Is.EqualTo("Registration evidence"));
        Assert.That(registered.Evidence, Does.Contain("FixtureSyncStartup.Register"));
        Assert.That(api.Status, Is.EqualTo("Review"));
        Assert.That(api.Evidence, Does.Contain("Multiplayer.API.SyncMethodAttribute"));
        Assert.That(mint.Status, Is.EqualTo("Review"));
        Assert.That(mint.Evidence, Does.Contain("DubsMintMenus.MP"));
    }

    [Test]
    public void FindsDirectAndHelperWritesOfPawnKindDefinitionsAndTheirRandomReaders()
    {
        var faction = findings.Single(row => row.Category == "Pawn definition write" &&
            row.Method.EndsWith("StartingPawnFixture.ApplyScenarioToSharedKind", StringComparison.Ordinal));
        var hediffs = findings.Single(row => row.Category == "Pawn definition write" &&
            row.Method.EndsWith("StartingPawnFixture.ApplyHediffOverride", StringComparison.Ordinal));
        var hediffRng = findings.Single(row => row.Category == "Pawn RNG dependency" && row.Method == "Verse.PawnGenerator.GeneratePawn");
        var recruitPredicate = findings.Single(row => row.Category == "Pawn RNG dependency" &&
            row.Method.Contains("WandererJoinFixture", StringComparison.Ordinal));

        Assert.That(faction.Evidence, Does.Contain("writes Verse.PawnKindDef.defaultFactionType").And.Contain("shared definition source"));
        Assert.That(hediffs.Evidence, Does.Contain("writes Verse.PawnKindDef.techHediffsChance").And.Contain("ApplyScenarioToSharedKind"));
        Assert.That(hediffRng.Evidence, Does.Contain("ApplyHediffOverride").And.Contain("RollImplant -> Verse.Rand.get_Int"));
        Assert.That(recruitPredicate.Evidence, Does.Contain("reads Verse.PawnKindDef.defaultFactionType").And.Contain("GenerateRecruit"));
        Assert.That(findings.Any(row => row.Category.StartsWith("Pawn ", StringComparison.Ordinal) &&
            (row.Method.EndsWith(".PeekFaction", StringComparison.Ordinal) || row.Method.EndsWith("PawnKindDef..ctor", StringComparison.Ordinal))), Is.False);
    }

    [TestCase("StartingPawnFixture.GenerateStartingPawn", "starter pawns")]
    [TestCase("RaidFixture.GenerateRaidPawn", "raids or faction groups")]
    [TestCase("WandererJoinFixture.GenerateRecruit", "recruits or join incidents")]
    public void FindsPawnGenerationEntryPoints(string method, string context)
    {
        var finding = findings.Single(row => row.Category == "Pawn generation entry" &&
            row.Method.EndsWith(method, StringComparison.Ordinal));
        Assert.That(finding.Evidence, Does.Contain(context).And.Contain("Verse.PawnGenerator.GeneratePawn"));
    }

    [Test]
    public void FindsARecruitPathThatUsesTheViewedMapAndRandom()
    {
        var finding = findings.Single(row => row.Category == "Pawn local map dependency" &&
            row.Method.EndsWith("WandererJoinFixture.Disguise", StringComparison.Ordinal));
        Assert.That(finding.Evidence, Does.Contain("Verse.Find.get_CurrentMap").And.Contain("Verse.Rand.get_Int"));
    }

    [Test]
    public void FindsViewportDependentRandomnessInRaidEffects()
    {
        var finding = findings.Single(row => row.Category == "Pawn presentation RNG" &&
            row.Method.EndsWith("RaidFixture.OpenRaidPortal", StringComparison.Ordinal));
        Assert.That(finding.Evidence, Does.Contain("FleckMaker.ShouldSpawnMotesAt").And.Contain("Verse.Rand.get_Int"));
    }

    [Test]
    public void FindsViewedMapAffectingRaidRosterWithoutRandomCalls()
    {
        var finding = findings.Single(row => row.Category == "Pawn local map dependency" &&
            row.Method.EndsWith("RaidFixture.LimitRaid", StringComparison.Ordinal));
        Assert.That(finding.Evidence, Does.Contain("Verse.Find.get_CurrentMap").And.Contain("WorldPawns.RemovePawn"));
    }

    [Test]
    public void FindsJobAllocationDependingOnACachedWeaponListAndLocalGodMode()
    {
        var decisions = findings.Where(row => row.Category == "Job decision input" &&
            row.Method.EndsWith("JobInputFixture.EquipFallback", StringComparison.Ordinal)).ToArray();
        Assert.That(decisions, Has.Length.EqualTo(2));
        Assert.That(decisions.Any(row => row.Evidence.Contains("weaponListCached", StringComparison.Ordinal)), Is.True);
        Assert.That(decisions.Any(row => row.Evidence.Contains("Verse.DebugSettings.godMode", StringComparison.Ordinal)), Is.True);
    }

    [Test]
    public void FindsRandomWorkEligibilityChecks()
    {
        var finding = findings.Single(row => row.Category == "Work eligibility RNG" &&
            row.Method.EndsWith("JobInputFixture.JobOnCell", StringComparison.Ordinal));
        Assert.That(finding.Evidence, Does.Contain("eligibility probe").And.Contain("Verse.Rand.get_Int"));
    }

    [Test]
    public void FindsWorkEligibilityThatCanPopulateTheMeleeVerbCache()
    {
        var finding = findings.Single(row => row.Category == "Work eligibility RNG" &&
            row.Method.EndsWith("JobInputFixture.JobOnThing", StringComparison.Ordinal));
        Assert.That(finding.Evidence, Does.Contain("RimWorld.Pawn_MeleeVerbs.TryGetMeleeVerb"));
    }

    [Test]
    public void FindsJobAllocationsReachableFromAvailabilityQueries()
    {
        var finding = findings.Single(row => row.Category == "Availability job allocation" &&
            row.Method.EndsWith("JobInputFixture.Available", StringComparison.Ordinal));
        Assert.That(finding.Evidence, Does.Contain("CreateFallback").And.Contain("Verse.JobMaker.MakeJob"));
    }

    [Test]
    public void FindsWorkScannersThatDependOnTheIncrementalHaulablesCache()
    {
        var finding = findings.Single(row => row.Category == "Hauling candidate cache" &&
            row.Method.EndsWith("JobInputFixture.PotentialWorkThingsGlobal", StringComparison.Ordinal));
        Assert.That(finding.Evidence, Does.Contain("RimWorld.ListerHaulables.ThingsPotentiallyNeedingHauling"));
    }

    [Test]
    public void FindsDetonationTimersOmittedFromCheckpointSerialization()
    {
        var timers = findings.Where(row => row.Category == "Unsaved detonation timer").ToArray();
        Assert.That(timers.Select(row => row.Method), Has.Some.EndsWith("UnsavedDetonationFixture.Tick"));
        Assert.That(timers.Select(row => row.Method), Has.None.EndsWith(".SavedDetonationFixture.Tick"));
    }

    [Test]
    public void FindsAJobRuleReadingAProcessLocalWorkerFromADifferentMethod()
    {
        var finding = findings.Single(row => row.Category == "Shared job context" &&
            row.Method.EndsWith("ForbidJobContextFixture.IsForbiddenForGuest", StringComparison.Ordinal));
        Assert.That(finding.Evidence, Does.Contain("currentWorker").And.Contain("RememberJobWorker"));
    }
}
