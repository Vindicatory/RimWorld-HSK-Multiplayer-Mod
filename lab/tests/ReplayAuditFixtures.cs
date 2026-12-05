namespace Verse
{
    internal abstract class Designator { }
}

namespace RimWorld
{
    internal class Designator_Build : Verse.Designator
    {
        public Designator_Build(int definition) { }
    }

    internal static class FilthMaker
    {
        public static void TryMakeFilth(int cell) { }
    }
}

namespace AuditFixtures
{
    internal sealed class CategoryItem : RimWorld.Designator_Build
    {
        public CategoryItem(int def) : base(def) { }
    }

    internal abstract class AbstractOrder : Verse.Designator
    {
        protected AbstractOrder(int def) { }
    }

    internal sealed class SimpleOrder : Verse.Designator { }

    internal class GearList { }
    internal sealed class PersonalGear : GearList
    {
        private readonly GearList data = new();
        public GearList Personal => data;
    }

    internal static class GearCommands
    {
        private static readonly Dictionary<int, GearList> registered = new();
        public static GearList GetById(int id) => registered[id];
        [Multiplayer.API.SyncMethod]
        public static void Equip(GearList gear) { }
        public static void Inspect(GearList gear) { }
    }

    internal sealed class VisualShooter
    {
        public int DrawPos => 1;
        public void Fire() => Drop(DrawPos);
        private static void Drop(int cell) => RimWorld.FilthMaker.TryMakeFilth(cell);
        private static void ShowFleck(int cell) { }
        public void DrawThenSimulate()
        {
            ShowFleck(DrawPos);
            Drop(12);
        }
    }
}
