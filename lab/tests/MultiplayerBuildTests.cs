using System.IO.Compression;
using NUnit.Framework;

namespace HskLab.Tests;

[Platform("Win")]
public class MultiplayerBuildTests
{
    private string root = null!;
    private string overlay = null!;
    private string patches = null!;
    private const string Project = "Source/Client/Multiplayer.csproj";
    private const string Upstream = "Source/Client/Upstream.cs";

    [SetUp]
    public void CreateArchive()
    {
        root = Path.Combine(Path.GetTempPath(), "hsk-mp-build-test-" + Guid.NewGuid().ToString("N"));
        patches = Path.Combine(root, "lab", "overrides", "multiplayer");
        overlay = Path.Combine(patches, "files");
        var downloads = Path.Combine(root, ".lab", "downloads");
        Directory.CreateDirectory(downloads);
        using var zip = ZipFile.Open(Path.Combine(downloads, LabCommands.SourceArchive), ZipArchiveMode.Create);
        WriteEntry(Project, "<Project />\n");
        WriteEntry(Upstream, "before\n");
        void WriteEntry(string path, string text)
        {
            using var writer = new StreamWriter(zip.CreateEntry($"Multiplayer-{LabCommands.MpCommit}/{path}").Open());
            writer.Write(text);
        }
    }

    [TearDown]
    public void RemoveArchive() => Directory.Delete(root, recursive: true);

    [Test]
    public void OverlayUpdatesReuseBuildIntermediatesAndRemoveDeletedFiles()
    {
        const string first = "Source/Client/First.cs";
        const string second = "Source/Client/Second.cs";
        SaveOverlay(first, "first");
        var source = Stage();
        var cached = Path.Combine(source, "Source", "Client", "obj", "cache");
        Directory.CreateDirectory(Path.GetDirectoryName(cached)!);
        File.WriteAllText(cached, "cached dependency");
        var staged = Path.Combine(source, first);
        File.SetLastWriteTimeUtc(staged, new DateTime(2010, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        DateTime timestamp = File.GetLastWriteTimeUtc(staged);

        Assert.That(Stage(), Is.EqualTo(source));
        Assert.That(File.GetLastWriteTimeUtc(staged), Is.EqualTo(timestamp));
        SaveOverlay(first, "changed");
        SaveOverlay(second, "added");
        Stage();
        Assert.That(File.ReadAllText(staged), Is.EqualTo("changed"));
        Assert.That(File.GetLastWriteTimeUtc(staged), Is.GreaterThan(timestamp));
        Assert.That(File.ReadAllText(Path.Combine(source, second)), Is.EqualTo("added"));

        File.Delete(Path.Combine(overlay, first));
        Stage();
        Assert.That(File.Exists(staged), Is.False);
        Assert.That(File.ReadAllText(cached), Is.EqualTo("cached dependency"));
        Assert.That(File.ReadAllText(Path.Combine(source, Upstream)), Is.EqualTo("before\n"));
    }

    [Test]
    public void ChangedPatchAndCleanBuildRecreateTheWorkspaceFromThePin()
    {
        Directory.CreateDirectory(patches);
        var source = Stage();
        var stale = Path.Combine(source, "stale-output");
        var patch = Path.Combine(patches, "0001-test.patch");
        File.WriteAllText(stale, "old output");
        File.WriteAllText(patch, $"--- a/{Upstream}\n+++ b/{Upstream}\n@@ -1 +1 @@\n-before\n+after\n");
        Stage();
        Assert.That(File.Exists(stale), Is.False);
        Assert.That(File.ReadAllLines(Path.Combine(source, Upstream)), Is.EqualTo(new[] { "after" }));

        File.WriteAllText(stale, "old output");
        Stage(clean: true);
        Assert.That(File.Exists(stale), Is.False);
        Assert.That(File.ReadAllLines(Path.Combine(source, Upstream)), Is.EqualTo(new[] { "after" }));
        File.Delete(patch);
        Stage();
        Assert.That(File.ReadAllText(Path.Combine(source, Upstream)), Is.EqualTo("before\n"));
    }

    [Test]
    public void NewOverlayCannotReplaceAnUpstreamFileInWarmWorkspace()
    {
        var source = Stage();
        SaveOverlay(Upstream, "replacement");
        Assert.That(() => Stage(), Throws.InvalidOperationException.With.Message.Contain("already exists upstream"));
        Assert.That(File.ReadAllText(Path.Combine(source, Upstream)), Is.EqualTo("before\n"));
    }

    [Test]
    public void DeploySkipsIdenticalAssembliesThatAreOpenForReading()
    {
        var source = Path.Combine(root, "new.dll");
        var destination = Path.Combine(root, "installed.dll");
        File.WriteAllText(source, "same assembly");
        File.Copy(source, destination);
        using (File.Open(destination, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.That(LabCommands.DeployFile(source, destination), Is.False);

        File.WriteAllText(source, "new assembly");
        Assert.That(LabCommands.DeployFile(source, destination), Is.True);
        Assert.That(File.ReadAllText(destination), Is.EqualTo("new assembly"));
    }

    [Test]
    public void DeployUpdatesTheNestedDefinitionInAnExistingProfile()
    {
        var source = Path.Combine(root, "Defs");
        var dest = Path.Combine(root, "game", "Defs");
        Directory.CreateDirectory(Path.Combine(source, "Nested"));
        string file = Path.Combine("Nested", "Fixture.xml");
        File.WriteAllText(Path.Combine(source, file), "<Defs/>");
        Assert.That(LabCommands.DeployDefinitions(source, dest), Is.EqualTo(1));
        File.WriteAllText(Path.Combine(source, file), "<Defs><ThingDef/></Defs>");
        Assert.That(LabCommands.DeployDefinitions(source, dest), Is.EqualTo(1));
        Assert.That(File.ReadAllText(Path.Combine(dest, file)), Is.EqualTo(File.ReadAllText(Path.Combine(source, file))));
        Assert.That(LabCommands.DeployDefinitions(source, dest), Is.Zero);
    }

    private string Stage(bool clean = false) => new LabCommands(root).PrepareBuildWorkspace(clean);

    private void SaveOverlay(string path, string content)
    {
        var destination = Path.Combine(overlay, path);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.WriteAllText(destination, content);
    }
}
