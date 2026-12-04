using System.Text.Json;
using HskLab.RngAudit;
using NUnit.Framework;

namespace HskLab.Tests;

public class CatalogAuditTests
{
    [Test]
    public void AuditsInactiveModsAndPluginFoldersWithoutReplacingActiveReports()
    {
        string run = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"catalog-{Guid.NewGuid():N}");
        try
        {
            Write("manifest.json", JsonSerializer.Serialize(new { hskRoot = Path.Combine(run, "hsk"), multiplayerExcludedMods = new[] { "test.excluded" } }));
            Write("Host/Config/ModsConfig.xml", "<ModsConfigData><version>1.5.4409</version><activeMods><li>test.active</li></activeMods></ModsConfigData>");
            Write("determinism-audit.tsv", "active report");
            Write("hsk/Mods/Active/About/About.xml", About("test.active"));
            Write("hsk/Mods/Excluded/About/About.xml", About("test.excluded"));
            Write("hsk/Mods/Optional/About/About.xml", About("test.optional"));
            Write("hsk/Mods/XmlOnly/About/About.xml", About("test.xml"));
            Write("hsk/Mods/Excluded/LoadFolders.xml", "<loadFolders><v1.4><li>1.4</li></v1.4><v1.5><li>1.5</li></v1.5></loadFolders>");
            Copy("hsk/Mods/Active/AssembliesCompat/Bridge.dll");
            Copy("hsk/Mods/Excluded/1.5/Plugins/Stable/Soyuz.dll");
            Copy("hsk/Mods/Excluded/1.4/Plugins/Old.dll");
            Copy("hsk/Mods/Optional/Assemblies/Optional.dll");

            ProfileAudit.WriteCatalog(run, TextWriter.Null);

            string catalog = File.ReadAllText(Path.Combine(run, "catalog-audit.tsv"));
            Assert.That(catalog, Does.Contain("test.active\tSupplemental DLLs\t1"));
            Assert.That(catalog, Does.Contain("test.excluded\tExcluded\t1"));
            Assert.That(catalog, Does.Contain("test.optional\tOptional\t1"));
            Assert.That(catalog, Does.Contain("test.xml\tOptional\t0"));
            Assert.That(File.ReadAllText(Path.Combine(run, "catalog-rng-audit.tsv")), Does.Contain("Soyuz.dll").And.Not.Contain("Old.dll"));
            Assert.That(File.ReadAllText(Path.Combine(run, "determinism-audit.tsv")), Is.EqualTo("active report"));
        }
        finally
        {
            Directory.Delete(run, recursive: true);
        }

        string About(string id) => $"<ModMetaData><packageId>{id}</packageId></ModMetaData>";
        void Write(string path, string text) => File.WriteAllText(Prepare(path), text);
        void Copy(string path) => File.Copy(typeof(AuditFixtures.ExternalRandom).Assembly.Location, Prepare(path));
        string Prepare(string relative)
        {
            string path = Path.Combine(run, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            return path;
        }
    }
}
