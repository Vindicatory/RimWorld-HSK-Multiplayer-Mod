using Multiplayer.Client;

namespace Multiplayer.Tests;

public class HskRelatedPawnReferencesTests
{
    [Test]
    public void SavingBothMapsBeforeRecoveringRelationsAvoidsDuplicatesAndPreservesRelationChains()
    {
        var refs = new HskRelatedPawnReferences<int>();
        foreach (int id in new[] { 704, 100, 704, 692 }) refs.Reference(id, id);
        refs.DeepSaved(692);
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
}
