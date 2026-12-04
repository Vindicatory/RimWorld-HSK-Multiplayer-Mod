using HskLab.RngAudit;
using NUnit.Framework;

namespace HskLab.Tests;

public class CommandInventoryTests
{
    private const string Module = "00000000-0000-0000-0000-000000000001";
    private const string OtherModule = "00000000-0000-0000-0000-000000000002";
    private string run = null!;

    [SetUp]
    public void CreateProfile()
    {
        run = Path.Combine(Path.GetTempPath(), $"hsk-command-inventory-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(run, "Host", "Config"));
        Directory.CreateDirectory(Path.Combine(run, "Client"));
        File.WriteAllText(Path.Combine(run, "Host", "Config", "ModsConfig.xml"),
            "<ModsConfigData><activeMods><li>sample.mod</li><li>quiet.mod</li></activeMods></ModsConfigData>");
        File.WriteAllText(Path.Combine(run, "catalog-audit.tsv"),
            "Package ID\tProfile status\noptional.mod\tOptional\n");
        File.WriteAllLines(Path.Combine(run, "determinism-audit.tsv"), new[]
        {
            "Category\tStatus\tPackage ID\tAssembly\tMethod\tMethod token\tIL offset\tEvidence\tModule MVID",
            $"Command sync\tReview\tsample.mod\tMods/Sample.dll\tSample.Toggle\t0x06000001\tIL_0010\tgizmo\t{Module}",
            $"Command sync\tReview\tsample.mod\tMods/Sample.dll\tSample.Toggle\t0x06000001\tIL_0020\tcallback\t{Module}",
            $"Command sync\tReview\tsample.mod\tMods/Other.dll\tSample.Toggle\t0x06000001\tIL_0010\tother module\t{OtherModule}",
            $"Command sync\tReview\tsample.mod\tMods/Sample.dll\tSample.Menu\t0x06000002\tIL_0010\tmenu\t{Module}",
        });
    }

    [TearDown]
    public void RemoveProfile()
    {
        var temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        Assert.That(Path.GetDirectoryName(Path.GetFullPath(run)), Is.EqualTo(temp).IgnoreCase);
        Directory.Delete(run, recursive: true);
    }

    [Test]
    public void LinksExactMethodsAndObservedDynamicActionsWithoutConfusingIdenticalTokens()
    {
        WriteLog("Host", "fingerprint", includeEnd: true);
        WriteLog("Client", "fingerprint", includeEnd: true);

        var lines = ReadInventory();
        var toggle = lines.Single(row => row[0] == "Static audit" && row[4] == Module && row[6] == "Sample.Toggle");
        var other = lines.Single(row => row[0] == "Static audit" && row[4] == OtherModule);
        var menu = lines.Single(row => row[0] == "Static audit" && row[6] == "Sample.Menu");
        Assert.Multiple(() =>
        {
            Assert.That(toggle[9], Is.EqualTo("11"));
            Assert.That(toggle[10], Is.EqualTo("11"));
            Assert.That(toggle[12], Does.Contain("Client:remote-replay"));
            Assert.That(toggle[14], Does.Contain("IL_0010").And.Contain("IL_0020"));
            Assert.That(other[9], Is.Empty);
            Assert.That(other[13], Is.EqualTo("Review entry point"));
            Assert.That(menu[9], Is.EqualTo("12"));
            Assert.That(menu[11], Does.Contain("Host:sync-action"));
            Assert.That(lines.Count(row => row[0] == "Runtime registry"), Is.EqualTo(2));
        });
        string packages = File.ReadAllText(Path.Combine(run, "command-inventory-packages.tsv"));
        Assert.That(packages, Does.Contain("quiet.mod\tActive\t0\t0\t0\t0").And.Contain("optional.mod\tOptional"));
    }

    [Test]
    public void LeavesPartialAndMissingPeerRegistriesUnverified()
    {
        WriteLog("Host", "fingerprint", includeEnd: true);
        WriteLog("Client", "fingerprint", includeEnd: false);
        using var activeLog = File.Open(Path.Combine(run, "Client", "Player.log"), FileMode.Append, FileAccess.Write, FileShare.Read);

        var lines = ReadInventory();
        var registry = lines.Where(row => row[0] == "Runtime registry").ToArray();
        Assert.That(registry, Has.Length.EqualTo(2));
        Assert.That(registry.All(row => row[10] == "" && row[13] == "Waiting for peer registry"), Is.True);
    }

    [Test]
    public void ReadsOnlyTheCaptureNamedByTheCurrentPlayerLog()
    {
        foreach (string role in new[] { "Host", "Client" })
        {
            WriteLog(role, "fingerprint", includeEnd: true);
            string directory = Path.Combine(run, role);
            string player = Path.Combine(directory, "Player.log");
            string capture = role == "Host" ? "current" : "previous";
            var lines = File.ReadAllLines(player);
            File.WriteAllLines(Path.Combine(directory, "HSK-CommandInventory.log"),
                new[] { $"HSK_COMMAND\tFILE\t{capture}" }.Concat(lines));
            File.WriteAllText(player, "HSK_COMMAND_FILE current\n");
        }

        var registry = ReadInventory().Where(row => row[0] == "Runtime registry").ToArray();
        Assert.That(registry, Has.Length.EqualTo(2));
        Assert.That(registry.All(row => row[9] != "" && row[10] == ""), Is.True);
    }

    private string[][] ReadInventory()
    {
        CommandInventory.Write(run, TextWriter.Null);
        return File.ReadAllLines(Path.Combine(run, "command-inventory.tsv")).Skip(1).Select(line => line.Split('\t')).ToArray();
    }

    private void WriteLog(string peer, string fingerprint, bool includeEnd)
    {
        var lines = new List<string>
        {
            $"HSK_COMMAND\tBEGIN\t{fingerprint}",
            $"HSK_COMMAND\tREG\t11\tsample.mod\tSample\t{Module}\t06000001\tSyncMethod\tSample.Toggle()\tplayer",
            $"HSK_COMMAND\tREG\t12\trwmt.multiplayer\tMultiplayer\t{OtherModule}\t-\tSyncAction\tGeneric action\tplayer",
        };
        if (includeEnd)
            lines.Add($"HSK_COMMAND\tEND\t{fingerprint}\t2");
        lines.Add($"HSK_COMMAND\tOBS\t{fingerprint}\tremote-replay\t11\tsample.mod\tSample\t{Module}\t06000001\t-");
        lines.Add($"HSK_COMMAND\tOBS\t{fingerprint}\tsync-action\t12\tsample.mod\tSample\t{Module}\t06000002\tSample.Menu()");
        File.WriteAllLines(Path.Combine(run, peer, "Player.log"), lines);
    }
}
