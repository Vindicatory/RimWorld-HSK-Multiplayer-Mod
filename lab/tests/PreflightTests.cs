using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using HskLab.RngAudit;
using NUnit.Framework;

namespace HskLab.Tests
{
    public class PreflightTests
    {
        // Keep a call compiled against the SDK's newer Harmony in this assembly.
        private static Action NewerHarmonyCall(System.Reflection.MethodInfo method) =>
            HarmonyLib.AccessTools.MethodDelegate<Action>(method, null, true, null);

        [Test]
        public void RejectsMethodDelegateOverloadMissingFromPinnedHarmony()
        {
            var runtime = Path.Combine(AppContext.BaseDirectory, "../../../../../.lab/hsk-source",
                "Hardcore-SK-501201033c53e758396c10df6e4ec354de327aa5/Mods/Harmony/Current/Assemblies/0Harmony.dll");
            if (!File.Exists(runtime)) Assert.Ignore("Fetch HSK to verify the pinned Harmony API.");
            var error = Assert.Throws<InvalidDataException>(() =>
                HarmonyCompatibility.Validate(typeof(PreflightTests).Assembly.Location, runtime));
            Assert.That(error!.Message, Does.Contain("AccessTools.MethodDelegate").And.Contain("parameters 4"));
        }

        private sealed class SaveMap { }
        private abstract class SavedSession { }
        private abstract class IntermediateSession : SavedSession { }
        private sealed class ValidSession : SavedSession
        {
            public ValidSession(SaveMap map) { }
        }
        private sealed class WrongConstructor : SavedSession
        {
            public WrongConstructor(SaveMap map, int faction) { }
        }
        private sealed class PrivateLoadConstructor : IntermediateSession
        {
            private PrivateLoadConstructor(SaveMap map) { }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void SynchronizedCallback(int value) { }

        private static void InlineableCallback(int value) { }

        [Test]
        public void VerifiesTheNoInliningFlagForSynchronizedCallbacks()
        {
            string assembly = typeof(PreflightTests).Assembly.Location;
            string type = typeof(PreflightTests).FullName!;
            const System.Reflection.MethodImplAttributes noInlining = System.Reflection.MethodImplAttributes.NoInlining;
            Assert.That(AssemblyAudit.HasMethodWithImplFlags(assembly, type, nameof(SynchronizedCallback), "Void", noInlining, "Int32"), Is.True);
            Assert.That(AssemblyAudit.HasMethodWithImplFlags(assembly, type, nameof(InlineableCallback), "Void", noInlining, "Int32"), Is.False);
        }

        [Test]
        public void RejectsSessionsThatCannotBeReconstructedFromASavedMap()
        {
            var missing = AssemblyAudit.MissingSaveConstructors(typeof(PreflightTests).Assembly.Location,
                typeof(SavedSession).FullName!, typeof(SaveMap).FullName!);

            Assert.That(missing, Is.EquivalentTo(new[]
            {
                typeof(WrongConstructor).FullName, typeof(PrivateLoadConstructor).FullName,
            }));
        }

        [TestCase("Plant_TickLong")]
        [TestCase("ThoughtHandler_TotalMoodOffset")]
        [TestCase("FutureSimulationPatch")]
        public void RejectsIdenticalOptimizerConfigsThatEnableSimulationCaches(string option)
        {
            string run = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"preflight-optimizer-{Guid.NewGuid():N}");
            try
            {
                const string mpId = "rwmt.multiplayer";
                const string optimizer = PerformanceOptimizerCompatibility.Package;
                Write("game/Mods/Multiplayer/About/About.xml", About(mpId));
                Write("game/Mods/Performance Optimizer/About/About.xml", About(optimizer));
                string game = CopyAssembly("game/RimWorldWin64_Data/Managed/Assembly-CSharp.dll");
                string mp = CopyAssembly("game/Mods/Multiplayer/AssembliesCustom/Multiplayer.dll");
                string optimizerDll = CopyAssembly("game/Mods/Performance Optimizer/Assemblies/PerformanceOptimizer.dll");
                var inventory = PerformanceOptimizerCompatibility.ReadInventory(optimizerDll);
                Assert.That(inventory.Options, Does.Contain("PerformanceOptimizer.Optimization_" + option));
                Assert.That(inventory.Options, Does.Not.Contain("PerformanceOptimizer.SimulatedThrottle"));
                Write("manifest.json", JsonSerializer.Serialize(new
                {
                    gameAssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(game))),
                    multiplayerSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(mp))),
                }));
                foreach (string role in new[] { "Host", "Client" })
                {
                    Write($"{role}/Config/ModsConfig.xml", Mods(mpId, optimizer));
                    string config = Path.Combine(run, role, "Config", PerformanceOptimizerCompatibility.SettingsFile);
                    PerformanceOptimizerCompatibility.Configure(config, inventory);
                    var settings = XDocument.Load(config);
                    settings.Descendants("li").Single(item => (string?)item.Attribute("Class") ==
                        "PerformanceOptimizer.Optimization_" + option).Element("enabled")!.Remove();
                    settings.Save(config);
                }

                Assert.That(ProfileAudit.WritePreflight(run, TextWriter.Null), Is.False);
                string report = File.ReadAllText(Path.Combine(run, "preflight.tsv"));
                Assert.That(report, Does.Contain("Unreviewed SHA-256"));
                Assert.That(report, Does.Contain($"Host: PerformanceOptimizer.Optimization_{option}.")
                    .And.Contain($"Client: PerformanceOptimizer.Optimization_{option}."));
                string optimizerAudit = File.ReadAllText(Path.Combine(run, "optimizer-audit.tsv"));
                Assert.That(optimizerAudit, Does.Contain($"PerformanceOptimizer.Optimization_{option}\tBlock\tUnsafe\tUnsafe"));
                foreach (string role in new[] { "Host", "Client" })
                    PerformanceOptimizerCompatibility.Configure(Path.Combine(run, role, "Config", PerformanceOptimizerCompatibility.SettingsFile), inventory);
                Assert.That(ProfileAudit.WritePreflight(run, TextWriter.Null), Is.False);
                report = File.ReadAllText(Path.Combine(run, "preflight.tsv"));
                Assert.That(report, Does.Contain("Unreviewed SHA-256").And.Not.Contain("Performance Optimizer simulation settings"));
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

            string CopyAssembly(string relative)
            {
                string path = Path.Combine(run, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.Copy(typeof(PreflightTests).Assembly.Location, path);
                return path;
            }
        }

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

        [TestCase(false, false, false, true)]
        [TestCase(true, false, false, false)]
        [TestCase(false, true, false, false)]
        [TestCase(false, false, true, false)]
        public void ChecksLoadOrderAndBindingsWithoutLoadingTheAssemblies(bool reorder, bool wrongPatch, bool plantingDlc, bool expected)
        {
            string run = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"preflight-{Guid.NewGuid():N}");
            const string mpId = "rwmt.multiplayer";
            const string hskId = "skyarkhangel.hsk";
            const string appearance = "skyarkhangel.rimthemeslite";
            const string ideology = "ludeon.rimworld.ideology";
            try
            {
                string[] host = { hskId, mpId, appearance };
                string[] client = reorder ? new[] { mpId, hskId, appearance } : host;
                if (plantingDlc)
                    Write("game/Data/Ideology/About/About.xml", About(ideology));
                Write("Host/Config/ModsConfig.xml", Mods(plantingDlc ? host.Append(ideology).ToArray() : host));
                Write("Client/Config/ModsConfig.xml", Mods(plantingDlc ? client.Append(ideology).ToArray() : client));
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
                Assert.That(report.Contains("Error\tPlanting command binding", StringComparison.Ordinal), Is.EqualTo(plantingDlc));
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

namespace PerformanceOptimizer
{
    internal abstract class Optimization { }
    internal abstract class SimulatedThrottle : Optimization { }
    internal sealed class Optimization_Plant_TickLong : SimulatedThrottle { }
    internal sealed class Optimization_ThoughtHandler_TotalMoodOffset : Optimization { }
    internal sealed class Optimization_FutureSimulationPatch : SimulatedThrottle { }
    internal sealed class Optimization_PlantFallColors_GetFallColorFactor : Optimization { }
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
