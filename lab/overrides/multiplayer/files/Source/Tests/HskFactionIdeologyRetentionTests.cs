using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using RimWorld;
using Verse;

namespace Multiplayer.Tests
{
    public class HskFactionIdeologyRetentionTests
    {
        [Test]
        public void RemovalWaitsUntilTheLastPrimaryOrMinorFactionReferenceIsReleased()
        {
            var harmony = new Harmony("hsk.tests.faction-ideology");
            var manager = new IdeoManager();
            var ideology = new Ideo();
            var other = new Ideo();
            var first = new FactionIdeosTracker { Primary = ideology };
            var second = new FactionIdeosTracker { Primary = other, Minor = { ideology } };
            var factions = Find.FactionManager.AllFactions;
            try
            {
                harmony.CreateClassProcessor(typeof(HskFactionIdeologyRetention)).Patch();
                manager.Registered.Add(ideology);
                factions.AddRange(new[] { new Faction(), new Faction { ideos = first }, new Faction { ideos = second } });
                Assert.That(manager.Remove(ideology), Is.False);
                second.Minor.Clear();
                Assert.That(manager.Remove(ideology), Is.False);
                second.Minor.Add(ideology);
                first.Primary = other;
                Assert.That(manager.Remove(ideology), Is.False);
                Assert.That(manager.Registered, Does.Contain(ideology));
                Assert.That(manager.RemovalCalls, Is.Zero);
                second.Minor.Clear();
                Assert.That(manager.Remove(ideology), Is.True);
                Assert.That(manager.Remove(ideology), Is.False);
                Assert.That(manager.RemovalCalls, Is.EqualTo(2));
            }
            finally
            {
                factions.Clear();
                harmony.UnpatchAll(harmony.Id);
            }
        }
    }
}

namespace RimWorld
{
    internal sealed class Ideo { }
    internal sealed class FactionManager { public List<Faction> AllFactions { get; } = new(); }
    internal sealed class FactionIdeosTracker
    {
        public Ideo? Primary;
        public List<Ideo> Minor { get; } = new();
        public bool Has(Ideo ideo) => Primary == ideo || Minor.Contains(ideo);
    }

    internal sealed class IdeoManager
    {
        public HashSet<Ideo> Registered { get; } = new();
        public int RemovalCalls;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public bool Remove(Ideo ideo)
        {
            RemovalCalls++;
            return Registered.Remove(ideo);
        }
    }
}
