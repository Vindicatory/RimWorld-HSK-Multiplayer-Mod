using Multiplayer.Client;
using Multiplayer.Client.Patches;
using NUnit.Framework;

namespace Tests;

public class HskPlantingOrdersTests
{
    [Test]
    public void ReservesTwoCompatibleSoilCellsWithoutPreparingRejectedCells()
    {
        var prepared = new List<int>();
        var footprint = new HskFixtureFootprint<int>((cell, _) => cell != 16, (cell, _) => prepared.Add(cell));

        var cells = footprint.ReserveSeparatedPair(new[] { 10, 11, 16, 19 }, HskFixtureSurface.Soil,
            (first, second) => Math.Abs(first - second) > 5);

        Assert.That(cells, Is.EqualTo(new[] { 10, 19 }));
        Assert.That(prepared, Is.EqualTo(cells));
    }

    [Test]
    public void RevalidatesQueuedOrdersAndKeepsTheirOriginalOrder()
    {
        var cells = new List<int>();

        Assert.That(HskPlantingOrders.TryAdd(cells, 12, 2, _ => true), Is.True);
        Assert.That(HskPlantingOrders.TryAdd(cells, 12, 2, _ => true), Is.False);
        Assert.That(HskPlantingOrders.TryAdd(cells, 15, 2, _ => false), Is.False);
        Assert.That(HskPlantingOrders.TryAdd(cells, 17, 2, _ => true), Is.True);
        Assert.That(HskPlantingOrders.TryAdd(cells, 19, 2, _ => true), Is.False);
        Assert.That(cells, Is.EqualTo(new[] { 12, 17 }));
    }
}
