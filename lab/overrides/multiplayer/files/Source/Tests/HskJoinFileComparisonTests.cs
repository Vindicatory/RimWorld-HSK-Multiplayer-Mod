using Multiplayer.Client;

namespace Multiplayer.Tests;

public class HskJoinFileComparisonTests
{
    [Test]
    public void EquivalentSnapshotsUseRelativePathsFromTheSharedModList()
    {
        var host = new ModFileDict();
        host.Add("shared.core", new ModFile(@"C:\Host\Core\A.dll", @"\Assemblies\A.dll", 123));
        host.Add("shared.core", new ModFile(@"C:\Host\Core\B.xml", @"Defs\B.xml", 456));

        var client = new ModFileDict();
        client.Add("shared.core", new ModFile(@"D:\Client\Core\B.xml", "Defs/B.xml", 456));
        client.Add("shared.core", new ModFile(null, "Assemblies/A.dll", 123));
        client.Add("other.package", new ModFile(null, "Assemblies/C.dll", 789));

        var shared = new[] { "shared.core" };
        Assert.That(host.MatchesForMods(client, shared), Is.True);
        Assert.That(client.MatchesForMods(host, shared), Is.True);
    }

    [TestCase("shared.core", "Assemblies/A.dll", 124)]
    [TestCase("shared.core", "Assemblies/B.dll", 123)]
    [TestCase("other.package", "Assemblies/A.dll", 123)]
    public void DetectsChangedHashesPathsAndPackages(string package, string path, int hash)
    {
        var host = new ModFileDict();
        host.Add("shared.core", new ModFile(null, "Assemblies/A.dll", 123));
        var client = new ModFileDict();
        client.Add(package, new ModFile(null, path, hash));

        Assert.That(host.DictsEqual(client), Is.False);
        Assert.That(client.DictsEqual(host), Is.False);
    }

    [Test]
    public void DetectsAnAdditionalGameplayFileWithinASharedPackage()
    {
        var host = new ModFileDict();
        host.Add("shared.core", new ModFile(null, "Defs/A.xml", 123));
        var client = new ModFileDict();
        client.Add("shared.core", new ModFile(null, "Defs/A.xml", 123));
        client.Add("shared.core", new ModFile(null, "Patches/B.xml", 456));

        Assert.That(host.DictsEqual(client), Is.False);
        Assert.That(client.DictsEqual(host), Is.False);
    }
}
