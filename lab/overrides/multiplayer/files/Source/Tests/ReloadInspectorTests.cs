using System;
using System.Collections.Generic;
using Multiplayer.Client.Saving;

namespace Multiplayer.Tests;

public class ReloadInspectorTests
{
    [Test]
    public void ChoosesTheSameEligibleBioSubjectFromEitherPawnOrder()
    {
        var colonists = new[] { (Id: 8, HasBio: true), (Id: 2, HasBio: false), (Id: 4, HasBio: true) };
        Assert.That(ReloadInspector.ProbeSubject(colonists, pawn => pawn.HasBio, pawn => pawn.Id).Id, Is.EqualTo(4));
        Assert.That(ReloadInspector.ProbeSubject(colonists.Reverse(), pawn => pawn.HasBio, pawn => pawn.Id).Id, Is.EqualTo(4));
    }

    [TestCase(true, false, false, true)]
    [TestCase(true, true, true, true)]
    [TestCase(true, true, false, false)]
    [TestCase(false, false, true, false)]
    public void RequestsTheThemeAfterMenuBypassOrAssetReset(bool initialized, bool saved, bool changed, bool expected) =>
        Assert.That(ReloadInspector.NeedsThemeApplication(initialized, saved, changed), Is.EqualTo(expected));

    [Test]
    public void ReopensTheNewVisibleTabWithItsOpenCallback()
    {
        var hidden = new Tab(false);
        var current = new Tab(true);
        var reopened = new List<Tab>();

        Assert.That(ReloadInspector.Reopen(new[] { hidden, current }, typeof(Tab), tab => tab.Visible, reopened.Add), Is.True);
        Assert.That(reopened, Is.EqualTo(new[] { current }));
        Assert.That(ReloadInspector.Reopen(new[] { hidden }, typeof(Tab), tab => tab.Visible, reopened.Add), Is.False);
        Assert.That(reopened, Has.Count.EqualTo(1));
    }

    private sealed record Tab(bool Visible);

    [TestCase(true)]
    [TestCase(false)]
    public void RestoreSelectsResolvedItemsInOrderBeforeCheckingTab(bool tabVisible)
    {
        var selected = new List<int>();
        var tab = ReloadInspector.Restore(new[] { 7, -1, 3 }, id => id > 0, selected.Add, typeof(string), type =>
        {
            Assert.That(selected, Is.EqualTo(new[] { 7, 3 }));
            return tabVisible && type == typeof(string);
        });
        Assert.That(selected, Is.EqualTo(new[] { 7, 3 }));
        Assert.That(tab, Is.EqualTo(tabVisible ? typeof(string) : null));
    }

    [Test]
    public void MissingSelectionDoesNotQueryPawnTabs()
    {
        Assert.That(ReloadInspector.Restore(Array.Empty<int>(), _ => true, _ => Assert.Fail(),
            typeof(string), _ => throw new InvalidOperationException()), Is.Null);
    }

    [Test]
    public void ArchiveIncludesEarlierStanceChangesOnlyForTheDivergingPawn()
    {
        var buffer = new Client.Desyncs.HskJobTraceBuffer();
        buffer.Add(90, 7, "90 setStance warmup");
        buffer.Add(91, 8, "91 setStance other");
        buffer.Add(100, 7, "100 tick");
        var report = buffer.Format(100, 7);
        Assert.That(report, Does.Contain("warmup").And.Contain("100 tick").And.Not.Contain("other"));
    }

    [TestCase(true, true, true, false)]
    [TestCase(true, true, false, true)]
    [TestCase(true, false, false, false)]
    [TestCase(false, true, false, true)]
    public void ReloadReusesOnlyAnExistingCameraLoader(bool reload, bool camera, bool loader, bool expected) =>
        Assert.That(ReloadInspector.NeedsThemeLoader(reload, camera, loader), Is.EqualTo(expected));
}
