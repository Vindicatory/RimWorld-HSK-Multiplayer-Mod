using HskLab.RngAudit;
using NUnit.Framework;

namespace HskLab.Tests;

[TestFixture]
public class DeterminismAuditTests
{
    private IReadOnlyList<DeterminismFinding> findings = null!;

    [OneTimeSetUp]
    public void ScanFixture() => findings = AssemblyAudit.ScanDeterminism(typeof(AuditFixtures.CacheFixture).Assembly.Location);

    [Test]
    public void FindsABranchReadingALocalCacheWithoutAnyRandomCalls()
    {
        var finding = findings.Single(row => row.Method.EndsWith("CacheFixture.ForbiddenPrefix", StringComparison.Ordinal));
        Assert.That(finding.Category, Is.EqualTo("Local cache"));
        Assert.That(finding.Evidence, Does.Contain("static field AuditFixtures.CacheFixture.cachedResults"));
        Assert.That(findings.Any(row => row.Method.EndsWith("CacheFixture.ReadLiveState", StringComparison.Ordinal)), Is.False);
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

        Assert.That(foreign.Status, Is.EqualTo("Review"));
        Assert.That(foreign.Evidence, Does.Contain("mod-specific sync attribute"));
        Assert.That(registered.Status, Is.EqualTo("Registration evidence"));
        Assert.That(registered.Evidence, Does.Contain("FixtureSyncStartup.Register"));
        Assert.That(api.Status, Is.EqualTo("Review"));
        Assert.That(api.Evidence, Does.Contain("Multiplayer.API.SyncMethodAttribute"));
    }
}
