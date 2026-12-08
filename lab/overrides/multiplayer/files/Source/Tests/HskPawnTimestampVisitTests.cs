using Multiplayer.Client.Patches;
using Verse;

namespace Multiplayer.Tests
{
    public class HskPawnTimestampVisitTests
    {
        [TestCase(false, false, 21, 1)]
        [TestCase(true, false, -8, 1)]
        [TestCase(true, true, 21, 0)]
        [TestCase(true, false, 0, 0)]
        [TestCase(false, false, 0, 0)]
        public void TransfersVisitOnlyManagedPawnsChangingClocks(bool destroyed, bool discarded, int offset, int visits)
        {
            var pawn = new Pawn { Destroyed = destroyed, Discarded = discarded };
            var saver = new ScribeSaver();
            Scribe_Deep.LastPawn = null;
            HskPawnTimestampVisit.Visit(saver, pawn, offset);
            Assert.That(saver.Visits, Is.EqualTo(visits));
            if (visits > 0) Assert.That(Scribe_Deep.LastPawn, Is.SameAs(pawn));
        }
    }
}

namespace Verse
{
    internal interface IExposable { void ExposeData(); }

    internal sealed class ScribeSaver
    {
        internal int Visits;
        public string DebugOutputFor(IExposable target)
        {
            Visits++;
            Scribe_Deep.Look(ref target, false, "saveable");
            return "";
        }
    }

    internal static class Scribe_Deep
    {
        internal static Pawn? LastPawn;
        public static void Look<T>(ref T target, bool saveDestroyed, string label) where T : IExposable
        {
            if (target is Pawn pawn)
            {
                if (pawn.Discarded || (pawn.Destroyed && !saveDestroyed))
                    throw new InvalidOperationException($"Invalid deep traversal at {label}.");
                LastPawn = pawn;
            }
            target.ExposeData();
        }
    }
}
