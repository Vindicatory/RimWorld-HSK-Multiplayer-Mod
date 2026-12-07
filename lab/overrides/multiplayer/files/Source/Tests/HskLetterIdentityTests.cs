using Multiplayer.Client;
using NUnit.Framework;

namespace Tests;

public class HskLetterIdentityTests
{
    private abstract record Letter(int Id);
    private record Choice(int Id) : Letter(Id);
    private record Notice(int Id) : Letter(Id);

    [Test]
    public void LetterCommandUsesTheLiveLetterWithTheSerializedType()
    {
        var staleChoice = new Choice(72);
        var liveChoice = new Choice(72);
        var notice = new Notice(72);
        var archive = new Letter[] { notice, staleChoice };
        var active = new Letter[] { notice, liveChoice };

        Assert.That(HskLetterIdentity.Resolve(active, archive, 72, typeof(Choice), letter => letter.Id),
            Is.SameAs(liveChoice));
        Assert.That(HskLetterIdentity.Resolve(active[..1], archive, 72, typeof(Choice), letter => letter.Id),
            Is.SameAs(staleChoice));
        Assert.That(HskLetterIdentity.Resolve(active[..1], archive[..1], 72, typeof(Choice), letter => letter.Id),
            Is.Null);
    }

    [Test]
    public void RefusesAmbiguousActiveOrArchivedLetters()
    {
        var duplicates = new Letter[] { new Choice(72), new Choice(72) };
        Assert.That(HskLetterIdentity.Resolve(duplicates, duplicates[..1], 72, typeof(Choice), letter => letter.Id),
            Is.Null);
        Assert.That(HskLetterIdentity.Resolve(Array.Empty<Letter>(), duplicates, 72, typeof(Choice), letter => letter.Id),
            Is.Null);
    }
}
