using System.Security.Cryptography;
using System.Text.Json;
using HskLab.RngAudit;
using NUnit.Framework;

namespace HskLab.Tests
{
    public class PreflightTests
    {
        [Test]
        public void PreflightChecksTheExactGenericOverloadReferencedByTheConsumer()
        {
            var api = typeof(AuditFixtures.ExternalCommand).Assembly;
            var consumer = typeof(PreflightTests).Assembly.Location;
            var type = typeof(AuditFixtures.ExternalCommand).FullName!;
            Assert.That(AuditFixtures.ExternalCommand.Bind<int>(7, false), Is.EqualTo(7));
            Assert.That(AuditFixtures.ExternalCommand.Bind<int>(7, false, Array.Empty<AuditFixtures.BindingArgument>()), Is.EqualTo(7));
            Assert.That(AssemblyAudit.MissingApiMethods(consumer, api.Location, api.GetName().Name!, type), Is.Empty);
            // Preserve the assembly identity and both method names, changing only the long overload's parameter type.
            var image = File.ReadAllBytes(api.Location);
            int nameOffset = image.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes("BindingArgument\0"));
            Assert.That(nameOffset, Is.GreaterThanOrEqualTo(0));
            image[nameOffset] = (byte)'X';
            var older = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"legacy-{Guid.NewGuid():N}.dll");
            try
            {
                File.WriteAllBytes(older, image);
                var missing = AssemblyAudit.MissingApiMethods(consumer, older, api.GetName().Name!, type);
                Assert.That(missing, Has.Count.EqualTo(1));
                Assert.That(missing.Single(), Does.Contain(".Bind ").And.EndWith("!!0(Object,Boolean,AuditFixtures.BindingArgument[])"));
            }
            finally
            {
                File.Delete(older);
            }
        }

        [TestCase(false, false, true)]
        [TestCase(true, false, false)]
        [TestCase(false, true, false)]
        public void ChecksLoadOrderBinaryHashesAndWreckBindingWithoutLoadingTheAssemblies(bool reorder, bool wrongPatch, bool expected)
        {
            string run = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"preflight-{Guid.NewGuid():N}");
            const string mpId = "rwmt.multiplayer";
            const string hskId = "skyarkhangel.hsk";
            const string appearance = "skyarkhangel.rimthemeslite";
            try
            {
                Write("Host/Config/ModsConfig.xml", Mods(hskId, mpId, appearance));
                Write("Client/Config/ModsConfig.xml", reorder ? Mods(mpId, hskId, appearance) : Mods(hskId, mpId, appearance));
                Write("game/Mods/Multiplayer/About/About.xml", About(mpId));
                Write("game/Mods/Core_SK/About/About.xml", About(hskId));
                Write("game/Mods/RimThemesLite/About/About.xml", About(appearance));
                Write("Client/Config/Mod_RimThemesLite_RimThemesLite.xml", "<Settings />");
                Write("Host/Config/Mod_Core_SK_Core.xml", "<Settings><limit>1</limit></Settings>");
                Write("Client/Config/Mod_Core_SK_Core.xml", "<Settings><limit>2</limit></Settings>");
                string fixture = typeof(PreflightTests).Assembly.Location;
                string game = Copy("game/RimWorldWin64_Data/Managed/Assembly-CSharp.dll", fixture);
                string mp = Copy("game/Mods/Multiplayer/AssembliesCustom/Multiplayer.dll",
                    wrongPatch ? typeof(AuditFixtures.ExternalRandom).Assembly.Location : fixture);
                Write("manifest.json", JsonSerializer.Serialize(new
                {
                    gameAssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(game))),
                    multiplayerSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(mp))),
                }));

                Assert.That(ProfileAudit.WritePreflight(run, TextWriter.Null), Is.EqualTo(expected));
                string report = File.ReadAllText(Path.Combine(run, "preflight.tsv"));
                Assert.That(report.Contains("Error\tProfile parity", StringComparison.Ordinal), Is.EqualTo(reorder));
                Assert.That(report.Contains("Error\tWreck salvage binding", StringComparison.Ordinal), Is.EqualTo(wrongPatch));
                Assert.That(report, Does.Contain("Config parity\tMod_Core_SK_Core.xml"));
                Assert.That(report, Does.Not.Contain("Mod_RimThemesLite_"));

                File.AppendAllText(mp, "different binary bytes");
                Assert.That(ProfileAudit.WritePreflight(run, TextWriter.Null), Is.False);
                Assert.That(File.ReadAllText(Path.Combine(run, "preflight.tsv")), Does.Contain("Checksum differs for Multiplayer.dll"));
            }
            finally
            {
                Directory.Delete(run, recursive: true);
            }

            void Write(string relative, string content)
            {
                string path = Path.Combine(run, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, content);
            }

            string Copy(string relative, string from)
            {
                string path = Path.Combine(run, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.Copy(from, path);
                return path;
            }
        }

        private static string About(string id) => $"<ModMetaData><packageId>{id}</packageId></ModMetaData>";

        private static string Mods(params string[] ids) => "<ModsConfigData><version>1.5.4409 rev1118</version><activeMods>" +
            string.Concat(ids.Select(id => $"<li>{id}</li>")) + "</activeMods></ModsConfigData>";
    }
}

namespace RimWorld
{
    internal sealed class Faction { }
}

namespace Verse
{
    internal sealed class Building
    {
        public bool DeconstructibleBy(RimWorld.Faction faction) => faction != null;
    }
}

namespace Multiplayer.Client.Patches
{
    internal static class HskWreckSalvagePatch
    {
        public static void Postfix(Verse.Building building, ref bool result) => result = building != null;
    }
}
