using Multiplayer.Client.AsyncTime;
using Multiplayer.Common;
using NUnit.Framework;

namespace Multiplayer.Tests;

internal sealed class HskTimeSpeedsTests
{
    [Test]
    public void ToolbarIncludesAllSpeedsInTextureAndVoteOrder()
    {
        Assert.That(HskTimeSpeeds.Buttons, Is.EqualTo(new[]
        {
            TimeVote.Paused, TimeVote.Normal, TimeVote.Fast, TimeVote.Superfast, TimeVote.Ultrafast,
        }));
    }

    [Test]
    public void RelativeHotkeysCanReachAndLeaveUltrafastWithoutWrapping()
    {
        Assert.That(HskTimeSpeeds.Step(TimeVote.Superfast, faster: true), Is.EqualTo(TimeVote.Ultrafast));
        Assert.That(HskTimeSpeeds.Step(TimeVote.Ultrafast, faster: false), Is.EqualTo(TimeVote.Superfast));
        Assert.That(HskTimeSpeeds.Step(TimeVote.Ultrafast, faster: true), Is.Null);
        Assert.That(HskTimeSpeeds.Step(TimeVote.Paused, faster: false), Is.Null);
        Assert.That(HskTimeSpeeds.Step(null, faster: true), Is.Null);
    }

    [Test]
    public void MapAndWorldButtonsCycleThroughUltrafastInBothDirections()
    {
        Assert.That(HskTimeSpeeds.Cycle(TimeVote.Superfast, faster: true), Is.EqualTo(TimeVote.Ultrafast));
        Assert.That(HskTimeSpeeds.Cycle(TimeVote.Ultrafast, faster: true), Is.EqualTo(TimeVote.Paused));
        Assert.That(HskTimeSpeeds.Cycle(TimeVote.Paused, faster: false), Is.EqualTo(TimeVote.Ultrafast));
        Assert.That(HskTimeSpeeds.Cycle(TimeVote.Ultrafast, faster: false), Is.EqualTo(TimeVote.Superfast));
    }
}
