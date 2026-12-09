using Multiplayer.Client;

namespace Multiplayer.Tests;

public class HskRelatedPawnReferencesTests
{
    [Test]
    public void SavingBothMapsBeforeRecoveringRelationsAvoidsDuplicatesAndPreservesRelationChains()
    {
        var refs = new HskRelatedPawnReferences<int>();
        foreach (int id in new[] { 704, 100, 704, 692 }) refs.Reference(id, id);
        refs.DeepSaved(692, 692);
        var written = new List<int>();
        refs.Finish(id =>
        {
            written.Add(id);
            if (id == 704)
            {
                refs.Reference(704, 704);
                refs.Reference(705, 705);
            }
        });
        Assert.That(written, Is.EqualTo(new[] { 100, 704, 705 }));
        refs.Finish(_ => Assert.Fail("The same pawn was written twice."));
    }

    [Test]
    public void WorkPrioritiesKeepOnlyOwnersActuallyWrittenToThisSnapshot()
    {
        var refs = new HskRelatedPawnReferences<object>();
        var colonist = new object();
        var recovered = new object();
        var discarded = new object();
        var previousGame = new object();
        var work = new Dictionary<object, string>
            { [colonist] = "map", [recovered] = "world", [discarded] = "missing", [previousGame] = "old" };
        refs.Reference(3, discarded);
        refs.Reference(4, recovered);
        refs.DeepSaved(2, colonist);
        refs.Finish(pawn => { if (pawn == recovered) refs.DeepSaved(4, pawn); });
        var saved = refs.OwnedEntries(work);
        Assert.That(saved.Values, Is.EquivalentTo(new[] { "map", "world" }));
        Assert.That(work.Count, Is.EqualTo(4));
        Assert.That(refs.OwnedEntries<string>(null), Is.Null);
    }

    [Test]
    public void RitualParticipantsKeepTheirOrderAndUnrestrictedRitualsKeepTheirNullList()
    {
        var refs = new HskRelatedPawnReferences<int>();
        refs.DeepSaved(4, 4);
        refs.DeepSaved(7, 7);
        Assert.That(HskSnapshotReference.AvailableParticipants(new List<int> { 7, 2, 4 }, refs.IsOwned), Is.EqualTo(new[] { 7, 4 }));
        Assert.That(HskSnapshotReference.AvailableParticipants(new List<int> { 2 }, refs.IsOwned), Is.Empty);
        Assert.That(HskSnapshotReference.AvailableParticipants<int>(null, refs.IsOwned), Is.Null);
    }

    [Test]
    public void AFragmentAcceptsOnlyTheObjectItsReaderWouldResolve()
    {
        var pawn = new object();
        var directory = new Dictionary<string, object> { ["pawn"] = pawn };
        Assert.That(HskSnapshotReference.IsExternal(directory, "pawn", pawn), Is.True);
        Assert.That(HskSnapshotReference.IsExternal(directory, "pawn", new object()), Is.False);
        Assert.That(HskSnapshotReference.IsExternal(directory, "missing", pawn), Is.False);
        var stale = new object();
        var draft = new List<object> { stale, null, pawn };
        Assert.That(HskSnapshotReference.AvailableParticipants(draft,
            target => HskSnapshotReference.IsExternal(directory, "pawn", target)), Is.EqualTo(new[] { pawn }));
        Assert.That(draft[0], Is.SameAs(stale));
    }
}
