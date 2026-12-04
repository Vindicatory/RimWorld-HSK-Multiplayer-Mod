using Multiplayer.Client;

namespace Multiplayer.Tests;

public class HskHaulProgressTests
{
    [Test]
    public void DeliveryRequiresAnEarlierInventorySample()
    {
        var progress = new HskHaulProgress();
        Assert.That(progress.Observe(10, false, false, false), Is.Null);
        Assert.That(progress.Observe(12, true, false, false), Is.Null);
        Assert.That(progress.Observe(13, true, false, false), Is.Null);
        Assert.That(progress.Observe(35, false, true, false), Is.EqualTo("delivered"));
        Assert.That(progress.InventoryTick, Is.EqualTo(12));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RejectsDeliveryThatCouldHaveUsedAnotherHaulingPath(bool inInventory)
    {
        var progress = new HskHaulProgress();
        Assert.That(progress.Observe(12, inInventory, true, false), Is.EqualTo("delivered-without-inventory-haul"));
    }

    [TestCase(false, "pickup-timeout")]
    [TestCase(true, "unload-timeout")]
    public void ReportsTheMissingStageAtTheDeadline(bool pickedUp, string expected)
    {
        var progress = new HskHaulProgress();
        Assert.That(progress.Observe(6, pickedUp, false, false), Is.Null);
        Assert.That(progress.Observe(HskHaulProgress.TickBudget - 1, false, false, false), Is.Null);
        Assert.That(progress.Observe(HskHaulProgress.TickBudget, false, false, false), Is.EqualTo(expected));
    }

    [Test]
    public void ADeliveryAtTheDeadlinePassesIfPickupWasObserved()
    {
        var progress = new HskHaulProgress();
        progress.Observe(6, true, false, false);
        Assert.That(progress.Observe(HskHaulProgress.TickBudget, false, true, false), Is.EqualTo("delivered"));
    }

    [Test]
    public void DestroyingTheFixtureItemFailsEvenAfterPickup()
    {
        var progress = new HskHaulProgress();
        progress.Observe(6, true, false, false);
        Assert.That(progress.Observe(16, false, false, true), Is.EqualTo("target-destroyed"));
    }
}
