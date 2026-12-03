using HskLab.RngAudit;
using NUnit.Framework;

namespace HskLab.Tests;

public class RngAuditTests
{
    [Test]
    public void FindsRandomInAVisualHelperAndReportsTheTickCaller()
    {
        var findings = AssemblyAudit.Scan(typeof(RngFixture).Assembly.Location);
        var smoke = findings.Single(finding => finding.CallChain.First().EndsWith(".DrawSmoke", StringComparison.Ordinal));

        Assert.That(smoke.Category, Is.EqualTo("Visual"));
        Assert.That(smoke.CallChain.Select(name => name[(name.LastIndexOf('.') + 1)..]),
            Is.EqualTo(new[] { "DrawSmoke", "GetVariant", "Next" }));
        Assert.That(smoke.LocalConditions.Single(), Does.EndWith(".ShouldSpawnMotesAt"));
        Assert.That(smoke.TickCallers.Single(), Does.EndWith(".Tick"));
    }

    [Test]
    public void MarksExistingRandScopesAndAudioApiCallsInGameplayMethods()
    {
        var findings = AssemblyAudit.Scan(typeof(RngFixture).Assembly.Location);

        var scoped = findings.Single(finding => finding.CallChain.First().EndsWith(".DrawScoped", StringComparison.Ordinal));
        Assert.That(scoped.HasRandScopeOnPath, Is.True);
        var sound = findings.Single(finding => finding.CallChain.First().EndsWith(".HandleEvent", StringComparison.Ordinal));
        Assert.That(sound.Category, Is.EqualTo("Audio"));
        Assert.That(sound.HasRandScopeOnPath, Is.False);
    }

    [Test]
    public void ResolvesClosedGenericCallsAndLeavesGameplayMethodsForAnAllMethodsScan()
    {
        string fixture = typeof(RngFixture).Assembly.Location;
        var visualAndAudio = AssemblyAudit.Scan(fixture);
        var all = AssemblyAudit.Scan(fixture, includeOtherMethods: true);

        var audio = visualAndAudio.Single(finding => finding.CallChain.First().EndsWith(".PlaySound", StringComparison.Ordinal));
        Assert.That(audio.Category, Is.EqualTo("Audio"));
        Assert.That(audio.CallChain.Last(), Is.EqualTo("System.Random.Next"));
        Assert.That(visualAndAudio.Any(finding => finding.CallChain.First().EndsWith(".ChooseDamage", StringComparison.Ordinal)), Is.False);
        Assert.That(all.Any(finding => finding.Category == "Other" && finding.CallChain.First().EndsWith(".ChooseDamage", StringComparison.Ordinal)), Is.True);
    }

    [Test]
    public void ProfileAuditFindsRandomAcrossActiveAssembliesAndUsesSelectedLoadFolders()
    {
        string run = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"rng-profile-{Guid.NewGuid():N}");
        Directory.CreateDirectory(run);
        try
        {
            Write("Host/Config/ModsConfig.xml", "<ModsConfigData><version>1.5.4409 rev1120</version><activeMods><li>fixture.caller</li><li>fixture.dependency</li></activeMods></ModsConfigData>");
            Write("game/Mods/Caller/About/About.xml", "<ModMetaData><packageId>fixture.caller</packageId></ModMetaData>");
            Write("game/Mods/Dependency/About/About.xml", "<ModMetaData><packageId>FIXTURE.DEPENDENCY</packageId></ModMetaData>");
            Write("game/Mods/Dependency/LoadFolders.xml",
                "<loadFolders><v1.5><li>/</li><li IfModActive=\"missing, fixture.caller\">Current</li><li IfModNotActive=\"fixture.caller\">Excluded</li></v1.5><v1.4><li>Old</li></v1.4></loadFolders>");
            Write("game/Mods/Inactive/About/About.xml", "<ModMetaData><packageId>fixture.inactive</packageId></ModMetaData>");

            string dependency = typeof(AuditFixtures.ExternalRandom).Assembly.Location;
            string caller = typeof(RngFixture).Assembly.Location;
            Copy("game/Mods/Caller/Assemblies/Caller.dll", caller);
            Copy("game/Mods/Dependency/Current/Assemblies/Shared.dll", dependency);
            Copy("game/Mods/Dependency/Assemblies/Shared.dll", caller);
            Copy("game/Mods/Dependency/Old/Assemblies/Old.dll", caller);
            Copy("game/Mods/Dependency/Excluded/Assemblies/Excluded.dll", caller);
            Copy("game/Mods/Inactive/Assemblies/Inactive.dll", caller);

            using var log = new StringWriter();
            ProfileAudit.WriteReport(run, includeOtherMethods: false, log);

            string report = File.ReadAllText(Path.Combine(run, "rng-audit.tsv"));
            string determinism = File.ReadAllText(Path.Combine(run, "determinism-audit.tsv"));
            Assert.That(log.ToString(), Does.Contain("Auditing 2 DLLs from 2/2 active packages"));
            Assert.That(report, Does.Contain("fixture.caller\t"));
            Assert.That(report, Does.Contain("DrawExternal -> AuditFixtures.ExternalRandom.Choose -> System.Random.Next"));
            Assert.That(report, Does.Not.Contain("DrawExternalOverload ->"));
            Assert.That(determinism, Does.Contain("Local cache\tReview\tfixture.caller\t"));
            Assert.That(determinism, Does.Contain("Shared ID\tReview\tfixture.caller\t"));
            Assert.That(determinism, Does.Contain("Command sync\tReview\tfixture.caller\t"));
            Assert.That(determinism, Does.Contain("FixtureTurret.SetForbiddenAcrossAssemblies"));
            Assert.That(determinism, Does.Contain("calls Verse.ForbidUtility.SetForbidden"));
            Assert.That(determinism, Does.Not.Contain("fixture.inactive"));
        }
        finally
        {
            Directory.Delete(run, recursive: true);
        }

        void Write(string relative, string contents)
        {
            string path = Path.Combine(run, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, contents);
        }

        void Copy(string relative, string source)
        {
            string path = Path.Combine(run, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(source, path);
        }
    }

    private static class RngFixture
    {
        public static int Tick(int index) => DrawSmoke(index);

        public static int DrawSmoke(int variant)
        {
            if (!ShouldSpawnMotesAt())
                return 0;
            switch (variant)
            {
                case 0: return 2;
                case 1: return 9;
                case 2: return 5;
                case 3: return 14;
                case 4: return 3;
                default: return GetVariant(variant);
            }
        }

        public static int PlaySound() => GetVariant("sfx");
        public static int DrawExternal() => AuditFixtures.ExternalRandom.Choose(3);
        public static int DrawExternalOverload() => AuditFixtures.ExternalRandom.Choose("label");
        public static int ChooseDamage() => Random.Shared.Next(20);
        public static int HandleEvent()
        {
            Verse.Sound.SoundStarter.PlayOneShot();
            return Random.Shared.Next(20);
        }

        public static int DrawScoped()
        {
            Verse.Rand.PushState();
            try { return Random.Shared.Next(20); }
            finally { Verse.Rand.PopState(); }
        }

        private static bool ShouldSpawnMotesAt() => Environment.TickCount % 2 == 0;
        private static int GetVariant<T>(T payload) => Random.Shared.Next(payload == null ? 0 : 1, 9);
    }
}
