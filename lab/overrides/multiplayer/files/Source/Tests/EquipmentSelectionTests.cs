using System;
using System.Collections.Generic;
using Multiplayer.Client.Patches;

namespace Multiplayer.Tests;

public class EquipmentSelectionTests
{
    [TestCase(true, 2, 150, true)]
    [TestCase(false, 2, 150, false)]
    [TestCase(true, 1, 150, false)]
    [TestCase(true, 2, 149, false)]
    public void LoadoutPickupAcceptsAnotherStackOnlyForAFreshJobWithTheRequestedDefinitionAndCount(
        bool sameDefinition, int count, int jobId, bool expected)
    {
        var requested = (Id: 18895, Definition: new object());
        var selected = (Id: 18867, Definition: sameDefinition ? requested.Definition : new object());
        Assert.That(selected.Id, Is.Not.EqualTo(requested.Id));
        Assert.That(HskEquipmentSelection.MatchesPickup(selected.Definition, requested.Definition, count, 2, jobId, 149),
            Is.EqualTo(expected));
    }

    [TestCase(1, 0, 0, true, 1)]
    [TestCase(0, 0, 1, false, 1)]
    [TestCase(1, 1, 2, true, 2)]
    [TestCase(0, 1, 1, false, 0)]
    [TestCase(1, 0, 0, false, 0)]
    public void ReloadObservationCountsFreshAmmoAlreadyCarriedByAnInstantToil(
        int remaining, int carryBefore, int carryAfter, bool hasSpawnedTarget, int expected) =>
        Assert.That(HskEquipmentSelection.ObservedReloadCount(remaining, carryBefore, carryAfter, hasSpawnedTarget), Is.EqualTo(expected));
    [Test]
    public void ReloadTargetsRejectFailedDropsAndPreserveEnoughDistinctSpawnedAmmo()
    {
        var first = new AmmoTarget(true, 2);
        var second = new AmmoTarget(true, 3);
        var unreachable = new AmmoTarget(false, 50);
        AmmoTarget[] mixed = { null!, first, unreachable, first, second };

        Assert.That(HskEquipmentSelection.ReloadTargets(mixed, target => target.Spawned, target => target.Count, 5),
            Is.EqualTo(new[] { first, second }));
        Assert.That(HskEquipmentSelection.ReloadTargets(mixed, target => target.Spawned, target => target.Count, 6), Is.Null);
        Assert.That(HskEquipmentSelection.ReloadTargets(new[] { null!, unreachable }, target => target.Spawned,
            target => target.Count, 1), Is.Null);
    }

    private sealed record AmmoTarget(bool Spawned, int Count);

    [TestCase(2, 1, 1)]
    [TestCase(1, 2, 1)]
    public void ReloadCountStaysWithinTheOrderedAndAvailableAmounts(int stackAfterDrop, int ordered, int expected) =>
        Assert.That(HskEquipmentSelection.ReloadCount(stackAfterDrop, ordered), Is.EqualTo(expected));

    [Test]
    public void ReloadObservationAcceptsAmmoBeforeAndAfterQueueExtraction()
    {
        var ammo = new AmmoTarget(true, 5);
        var wrong = new AmmoTarget(true, 2);
        static bool Matches(AmmoTarget target) => target.Spawned && target.Count >= 5;

        Assert.That(HskEquipmentSelection.MatchesReloadTarget(null, new[] { wrong, ammo }, Matches), Is.True);
        Assert.That(HskEquipmentSelection.MatchesReloadTarget(ammo, null, Matches), Is.True);
        Assert.That(HskEquipmentSelection.MatchesReloadTarget(wrong, new[] { new AmmoTarget(false, 5) }, Matches), Is.False);
    }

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
