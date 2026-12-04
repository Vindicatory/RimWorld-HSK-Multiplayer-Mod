using Multiplayer.Client;

namespace Multiplayer.Tests;

public class HskBattleLayoutTests
{
    [Test]
    public void PlansFiveDistinctCellsForEachSideOfTheClickedPoint()
    {
        var formation = HskBattleLayout.Plan(new HskBattleLayout.Cell(40, 30), _ => true)!;

        Assert.That(formation.Player.Select(cell => cell.X), Is.All.EqualTo(33));
        Assert.That(formation.Opponent.Select(cell => cell.X), Is.All.EqualTo(47));
        Assert.That(formation.Player.Select(cell => cell.Z), Is.EqualTo(new[] { 30, 29, 31, 28, 32 }));
        Assert.That(formation.Player.Concat(formation.Opponent).Distinct().Count(), Is.EqualTo(10));
    }

    [Test]
    public void UsesFreeCellsBehindTheFrontRankWhenSomeSpotsAreBlocked()
    {
        static bool Clear(HskBattleLayout.Cell cell) => cell.X != 33;
        var formation = HskBattleLayout.Plan(new HskBattleLayout.Cell(40, 30), Clear)!;

        Assert.That(formation.Player.Select(cell => cell.X), Is.All.EqualTo(32));
        Assert.That(formation.Opponent.Select(cell => cell.X), Is.All.EqualTo(47));
        Assert.That(formation.Player.Concat(formation.Opponent).All(Clear), Is.True);
    }

    [Test]
    public void RejectsTheWholeBattleWhenOnlyOneSideHasRoom()
    {
        var formation = HskBattleLayout.Plan(new HskBattleLayout.Cell(40, 30), cell => cell.X > 40);
        Assert.That(formation, Is.Null);
    }
}
