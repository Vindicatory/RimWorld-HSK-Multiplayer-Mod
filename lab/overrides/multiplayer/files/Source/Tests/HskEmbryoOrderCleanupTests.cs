using Multiplayer.Client.Patches;
using NUnit.Framework;

namespace Tests;

public class HskEmbryoOrderCleanupTests
{
    private record Bill(bool Implant, object[]? Ingredients);

    [Test]
    public void CancelsOnlyOrdersForTheExactEmbryoWhenItsTargetHasAlreadyBeenCleared()
    {
        var embryo = new object();
        var other = new object();
        var otherImplant = new Bill(true, new[] { other });
        var otherOperation = new Bill(false, new[] { embryo });
        var bills = new List<Bill> { new(true, new[] { embryo }), otherImplant, new(true, new[] { embryo }), otherOperation };

        HskEmbryoOrderCleanup.Cancel(embryo, bills, bill => bill.Implant ? bill.Ingredients! : null!, bill => bills.Remove(bill));

        Assert.That(bills, Is.EqualTo(new[] { otherImplant, otherOperation }));
    }
}
