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
