using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using Verse;

namespace Multiplayer.Tests
{
    public class ExplosionCheckpointTests
    {
        [Test]
        public void ActiveExplosionScribesInheritedReferencesOnceAndRestoresItsOwnState()
        {
            var harmony = new Harmony("hsk-lab.tests.active-explosion");
            try
            {
                harmony.CreateClassProcessor(typeof(HskCeExplosionCheckpoint)).Patch();
                Scribe.Values.Clear();
                var explosion = new CombatExtended.ExplosionCE { height = 4.5f, radiusChange = true, toBeMerged = true };
                Scribe.mode = LoadSaveMode.Saving;
                Scribe_Collections.Labels.Clear();
                explosion.ExposeData();
                Assert.That(Scribe_Collections.Labels, Is.EqualTo(new[] { "damagedThings", "extra" }));
                var loaded = new CombatExtended.ExplosionCE();
                Scribe.mode = LoadSaveMode.LoadingVars;
                Scribe_Collections.Labels.Clear();
                loaded.ExposeData();
                Assert.That(Scribe_Collections.Labels, Is.EqualTo(new[] { "damagedThings", "extra" }));
                Assert.That((loaded.height, loaded.radiusChange, loaded.toBeMerged), Is.EqualTo((4.5f, true, true)));
            }
            finally
            {
                Scribe.mode = LoadSaveMode.Inactive;
                Scribe.Values.Clear();
                harmony.UnpatchAll(harmony.Id);
            }
        }
    }
}

namespace Verse
{
    internal static class Scribe_Collections
    {
        internal static readonly List<string> Labels = new();
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Look<T>(ref List<T> things, string label, int mode, params object[] args) => Labels.Add(label);
    }

    internal class Explosion
    {
        protected List<Thing> damagedThings = new();
        [MethodImpl(MethodImplOptions.NoInlining)]
        public virtual void ExposeData() => Scribe_Collections.Look(ref damagedThings, "damagedThings", 3);
    }
}

namespace CombatExtended
{
    internal sealed class ExplosionCE : Explosion
    {
        public float height;
        public bool radiusChange, toBeMerged;
        private List<Thing> extra = new();
        [MethodImpl(MethodImplOptions.NoInlining)]
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref damagedThings, "damagedThings", 3);
            Scribe_Collections.Look(ref extra, "extra", 3);
        }
    }
}
