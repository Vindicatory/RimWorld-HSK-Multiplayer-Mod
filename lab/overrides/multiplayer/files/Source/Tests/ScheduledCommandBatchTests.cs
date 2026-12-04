using Multiplayer.Common;

namespace Multiplayer.Tests;

public class ScheduledCommandBatchTests
{
    private const int Tick = 17;

    [Test]
    public void SamePacketOrderProducesTheSameWorldAndMapOrderAcrossFrameBoundaries()
    {
        Assert.That(Replay(drawBetweenPackets: true), Is.EqualTo(Replay(drawBetweenPackets: false)));
        Assert.That(Replay(drawBetweenPackets: true), Is.EqualTo(new[] { 2, 1, 3 }));
    }

    [Test]
    public void OpenBatchDoesNotConsumeCommandsEvenWhenTheFirstPacketHasAlreadyArrived()
    {
        var queues = NewQueues();
        queues[1].Enqueue(Command(1, 3));
        var applied = new List<int>();
        Assert.That(Dispatch(queues, applied, Tick), Is.False);
        Assert.That(applied, Is.Empty);
        Assert.That(queues[1].Count, Is.EqualTo(1));
    }

    [Test]
    public void ResumesTheSealedBatchAfterAWorldCommandSchedulesALongEvent()
    {
        var queues = NewQueues();
        queues[0].Enqueue(Command(1, ScheduledCommand.Global));
        queues[1].Enqueue(Command(2, 3));
        var applied = new List<int>();
        Assert.That(Dispatch(queues, applied, Tick + 1, () => true), Is.True);
        Assert.That(applied, Is.EqualTo(new[] { 1 }));
        Assert.That(Dispatch(queues, applied, Tick + 1), Is.False);
        Assert.That(applied, Is.EqualTo(new[] { 1, 2 }));
    }

    private static List<int> Replay(bool drawBetweenPackets)
    {
        var queues = NewQueues();
        var applied = new List<int>();
        queues[1].Enqueue(Command(1, 3));
        if (drawBetweenPackets)
            Dispatch(queues, applied, Tick);
        queues[0].Enqueue(Command(2, ScheduledCommand.Global));
        queues[1].Enqueue(Command(3, 3));
        Dispatch(queues, applied, Tick + 1);
        return applied;
    }

    private static Queue<ScheduledCommand>[] NewQueues() => new[] { new Queue<ScheduledCommand>(), new Queue<ScheduledCommand>() };

    private static bool Dispatch(Queue<ScheduledCommand>[] queues, List<int> applied, int tickUntil, Func<bool>? shouldYield = null) =>
        ScheduledCommandBatch.Run(Tick, tickUntil, queues, queue => queue,
            (_, command) => applied.Add(command.playerId), shouldYield ?? (() => false));

    private static ScheduledCommand Command(int id, int map) =>
        new(CommandType.Sync, Tick, ScheduledCommand.NoFaction, map, id, Array.Empty<byte>());
}
