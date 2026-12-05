using System;
using System.Collections.Generic;
using Multiplayer.Client.Patches;

namespace Multiplayer.Tests;

public class EquipmentSelectionTests
{
    private class Component { }
    private sealed class Derived : Component { }

    [Test]
    public void FixtureUsesTheFirstAssignableComponentIncludingSubclasses()
    {
        var first = new Derived();
        object[] components = { "noise", first, new Component(), new Derived() };
        Assert.That(HskEquipmentSelection.Component(components, typeof(Component), "rifle"), Is.SameAs(first));
        Assert.Throws<InvalidOperationException>(() => HskEquipmentSelection.Component(components, typeof(DateTime), "rifle"));
    }

    [Test]
    public void InventoryInsertionOrderCannotChangeGenericSlotConsumption()
    {
        var counts = new Dictionary<string, int> { ["steel"] = 2, ["ammo"] = 8 };
        HskEquipmentSelection.OrderCounts(counts, key => (string)key);
        Assert.That(counts.Keys, Is.EqualTo(new[] { "ammo", "steel" }));
        Assert.That(counts.Values, Is.EqualTo(new[] { 8, 2 }));
    }

    [Test]
    public void RaidEquipmentRequiresAReadyPawnAndAUsablePrimary()
    {
        string[] bag = { "invalid", "9", "2" };
        string Pick(bool ready) => HskEquipmentSelection.Primary(ready, bag, s => s != "invalid", int.Parse);
        Assert.That(Pick(false), Is.Null);
        Assert.That(Pick(true), Is.EqualTo("2"));
        Assert.That(HskEquipmentSelection.Primary(true, bag, s => false, int.Parse), Is.Null);
    }
}
