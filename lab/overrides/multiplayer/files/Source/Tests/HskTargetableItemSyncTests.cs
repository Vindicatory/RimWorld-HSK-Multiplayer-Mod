using System;
using Multiplayer.Client.Patches;
using NUnit.Framework;

namespace Multiplayer.Tests;

public sealed class HskTargetableItemSyncTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void UsesTheSentCasterAndRestoresPendingLocalTargeting(bool hasLocalCaster)
    {
        var local = hasLocalCaster ? new object() : null;
        var sent = new object();
        var slot = local;
        HskTargetingReplay.WithCaster(ref slot, sent, () =>
        {
            Assert.That(slot, Is.SameAs(sent));
            slot = null;
        });
        Assert.That(slot, Is.SameAs(local));
    }

    [Test]
    public void RestoresPendingLocalTargetingAfterAReplayException()
    {
        var local = new object();
        var sent = new object();
        var slot = local;
        Assert.Throws<InvalidOperationException>(() => HskTargetingReplay.WithCaster(ref slot, sent, () =>
        {
            Assert.That(slot, Is.SameAs(sent));
            throw new InvalidOperationException();
        }));
        Assert.That(slot, Is.SameAs(local));
    }
}
