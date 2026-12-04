using Multiplayer.Client;
using Multiplayer.Common;

namespace Multiplayer.Tests;

public class HskJoinBattleRegressionTests
{
    [TestCase(.1f, "Baseliner")]
    [TestCase(.75f, "Wasters")]
    [TestCase(1f, "Wasters")]
    public void BattleXenotypeRollUsesStableDefNameOrder(float roll, string expected)
    {
        var weights = new[] { ("Wasters", 3f), ("Baseliner", 1f), ("Ignored", 0f) };
        Assert.That(HskBattleXenotypes.Choose(weights, "Fallback", name => name, roll), Is.EqualTo(expected));
        Assert.That(HskBattleXenotypes.Choose(weights.Reverse(), "Fallback", name => name, roll), Is.EqualTo(expected));
    }

    [Test]
    public void BattleXenotypeRollHasAnExplicitFallbackForEmptySets()
    {
        Assert.That(HskBattleXenotypes.Choose(new[] { ("Ignored", 0f) }, "Baseliner", name => name, 0.5f),
            Is.EqualTo("Baseliner"));
    }

    [TestCase(ConnectionStateEnum.ClientJoining, true, false, false, false, false)]
    [TestCase(ConnectionStateEnum.ClientLoading, true, false, false, false, false)]
    [TestCase(ConnectionStateEnum.ClientPlaying, true, false, true, false, false)]
    [TestCase(ConnectionStateEnum.ClientPlaying, true, false, false, true, false)]
    [TestCase(ConnectionStateEnum.ClientPlaying, false, false, false, false, false)]
    [TestCase(ConnectionStateEnum.ClientPlaying, true, true, false, false, false)]
    [TestCase(ConnectionStateEnum.ClientPlaying, true, false, false, false, true)]
    public void CursorAndSelectionPacketsRequireAnActiveSession(ConnectionStateEnum state,
        bool focused, bool arbiter, bool simulating, bool desynced, bool expected)
    {
        Assert.That(ClientVisualPacketPolicy.CanSend(state, focused, arbiter, simulating, desynced), Is.EqualTo(expected));
    }
}
