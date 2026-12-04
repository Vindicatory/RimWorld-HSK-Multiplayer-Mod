namespace AuditFixtures
{
    internal static class StartingPawnFixture
    {
        public static int GenerateStartingPawn() => Verse.PawnGenerator.GeneratePawn(Verse.DefDatabase<Verse.PawnKindDef>.AllDefs[0]);

        public static void ApplyScenarioToSharedKind()
        {
            var kind = Verse.DefDatabase<Verse.PawnKindDef>.AllDefs[0];
            kind.defaultFactionType = 2;
            ApplyHediffOverride(kind);
        }

        private static void ApplyHediffOverride(Verse.PawnKindDef kind) => kind.techHediffsChance = 7;
    }

    internal static class RaidFixture
    {
        public static int GenerateRaidPawn(Verse.PawnKindDef kind) => Verse.PawnGenerator.GeneratePawn(kind);
        public static int PeekFaction(Verse.PawnKindDef kind) => kind.defaultFactionType;
        public static int OpenRaidPortal(bool visible)
        {
            RimWorld.FleckMaker.ThrowRaidGlow(visible);
            return Verse.Rand.Int;
        }

        public static void LimitRaid(RimWorld.Planet.WorldPawns roster)
        {
            if (Verse.Find.CurrentMap > 0)
                roster.RemovePawn();
        }
    }

    internal static class WandererJoinFixture
    {
        public static int GenerateRecruit(int faction)
        {
            var matches = Verse.DefDatabase<Verse.PawnKindDef>.AllDefs.Where(kind => kind.defaultFactionType == faction).ToArray();
            return Verse.PawnGenerator.GeneratePawn(matches[Verse.Rand.Int % matches.Length]);
        }

        public static int Disguise() => Verse.Find.CurrentMap + Verse.Rand.Int;
    }
}

namespace RimWorld
{
    internal static class FleckMaker
    {
        public static int ThrowRaidGlow(bool visible) => ShouldSpawnMotesAt(visible) ? Verse.Rand.Int : 0;

        private static bool ShouldSpawnMotesAt(bool visible) => visible;
    }
}

namespace RimWorld.Planet
{
    internal sealed class WorldPawns
    {
        public void RemovePawn() { }
    }
}

namespace Verse
{
    internal sealed class PawnKindDef
    {
        public int defaultFactionType = 1;
        public int techHediffsChance = 3;
    }

    internal static class DefDatabase<T> where T : new()
    {
        public static IReadOnlyList<T> AllDefs { get; } = new[] { new T() };
    }

    internal static class PawnGenerator
    {
        public static int GeneratePawn(PawnKindDef kind) => kind.techHediffsChance > 0 ? RollImplant() : 0;

        private static int RollImplant() => Rand.Int;
    }

    internal static class Find
    {
        public static int CurrentMap => 5;
    }
}
