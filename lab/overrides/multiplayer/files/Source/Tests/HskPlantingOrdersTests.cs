using Multiplayer.Client.Patches;
using NUnit.Framework;

namespace Tests;

public class HskPlantingOrdersTests
{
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
