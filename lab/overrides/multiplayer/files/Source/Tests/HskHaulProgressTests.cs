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
        int deadline = HskHaulProgress.TickBudget + (pickedUp ? 6 : 0);
        Assert.That(progress.Observe(deadline - 1, false, false, false), Is.Null);
        Assert.That(progress.Observe(deadline, false, false, false), Is.EqualTo(expected));
    }

    [Test]
    public void AnActiveHaulCanFinishAfterTheStageBudgetButCannotBypassTheRunDeadline()
    {
        var progress = new HskHaulProgress();
        progress.Observe(30, true, false, false);
        Assert.That(progress.Observe(631, true, false, false, working: true), Is.Null);
        Assert.That(progress.Observe(3000, true, false, false, working: true, runTimedOut: true), Is.EqualTo("unload-timeout"));
    }

    [Test]
    public void HaulerIncapacitationDoesNotEraseAnObservedDeliveryOrTurnIntoATimeout()
    {
        var progress = new HskHaulProgress();
        progress.Observe(30, true, false, false);
        Assert.That(progress.Observe(31, true, false, false, haulerIncapacitated: true), Is.EqualTo("hauler-incapacitated"));
        Assert.That(progress.Observe(31, false, true, false, haulerIncapacitated: true), Is.EqualTo("delivered"));
    }

    [Test]
    public void ADeliveryAtTheDeadlinePassesIfPickupWasObserved()
    {
        var progress = new HskHaulProgress();
        progress.Observe(6, true, false, false);
        Assert.That(progress.Observe(HskHaulProgress.TickBudget, false, true, false), Is.EqualTo("delivered"));
    }

    [TestCase(false, false, "storage-unavailable")]
    [TestCase(true, true, "cargo-outside-stockpile")]
    [TestCase(true, false, "unload-timeout")]
    public void FailedDeliveryDistinguishesLostStorageAndUnloadingElsewhere(bool storageValid, bool elsewhere, string expected)
        => Assert.That(HskHaulProgress.DiagnoseTimeout("unload-timeout", storageValid, elsewhere), Is.EqualTo(expected));

    [TestCase(true, "haul-interrupted-by-fleeing")]
    [TestCase(false, "storage-unavailable")]
    public void FailedDeliveryRetainsTheEarlierFleeingEvidence(bool storageValid, string expected)
        => Assert.That(HskHaulProgress.DiagnoseTimeout("unload-timeout", storageValid, elsewhere: true, fled: true), Is.EqualTo(expected));

    [Test]
    public void DestroyingTheFixtureItemFailsEvenAfterPickup()
    {
        var progress = new HskHaulProgress();
        progress.Observe(6, true, false, false);
        Assert.That(progress.Observe(16, false, false, true), Is.EqualTo("target-destroyed"));
    }
}
