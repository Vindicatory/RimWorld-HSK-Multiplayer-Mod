using Multiplayer.Common;

namespace Multiplayer.Tests;

public class HskRejoinCheckpointTests
{
    [Test]
    public async Task DesyncRejoinSharesARecoveryPointAndReplaysOnlyItsNewCommands()
    {
        var server = new MultiplayerServer(new ServerSettings { autoJoinPoint = AutoJoinPointFlags.Join });
        var world = server.worldData;
        SendDebugCommand(server, 1);

        world.PrepareDesyncRejoin(world.JoinPointRevision, isHost: false);
        var ready = world.WaitJoinPoint();
        Assert.That(ready.IsCompleted, Is.False);
        Assert.That(world.PendingJoinPointCause, Is.EqualTo(JoinPointCause.DesyncRejoin));
        int commands = server.commands.SentCmds;

        world.PrepareDesyncRejoin(world.JoinPointRevision, isHost: false);
        Assert.That(world.WaitJoinPoint(), Is.SameAs(ready));
        Assert.That(server.commands.SentCmds, Is.EqualTo(commands));

        SendDebugCommand(server, 2);
        world.EndJoinPointCreation();

        Assert.That(await ready, Is.SameAs(world));
        Assert.That(world.PendingJoinPointCause, Is.Null);
        var commandsAfterCheckpoint = world.mapCmds[1];
        Assert.That(commandsAfterCheckpoint, Has.Count.EqualTo(1));
        Assert.That(ScheduledCommand.Deserialize(new ByteReader(commandsAfterCheckpoint[0])).data, Is.EqualTo(new byte[] { 2 }));
    }

    [Test]
    public void ARejoinWaitingForAnExistingCheckpointKeepsItsOriginalCause()
    {
        var server = new MultiplayerServer(new ServerSettings { autoJoinPoint = AutoJoinPointFlags.Join });
        var world = server.worldData;
        Assert.That(world.TryStartJoinPointCreation(force: true, cause: JoinPointCause.Autosave), Is.True);
        var original = world.WaitJoinPoint();

        world.PrepareDesyncRejoin(world.JoinPointRevision, isHost: false);

        Assert.That(world.PendingJoinPointCause, Is.EqualTo(JoinPointCause.Autosave));
        Assert.That(world.WaitJoinPoint(), Is.SameAs(original));
        Assert.That(server.commands.SentCmds, Is.EqualTo(1));
    }

    [Test]
    public void RejoinReusesAPointAlreadyMadeAfterTheDesync()
    {
        var server = new MultiplayerServer(new ServerSettings { autoJoinPoint = AutoJoinPointFlags.Join });
        var world = server.worldData;
        int atFailure = world.JoinPointRevision;
        Assert.That(world.TryStartJoinPointCreation(force: true), Is.True);
        world.EndJoinPointCreation();
        int commands = server.commands.SentCmds;

        world.PrepareDesyncRejoin(atFailure, isHost: false);

        Assert.That(world.WaitJoinPoint().IsCompleted, Is.True);
        Assert.That(server.commands.SentCmds, Is.EqualTo(commands));
    }

    [TestCase(false, false, AutoJoinPointFlags.Join)]
    [TestCase(true, true, AutoJoinPointFlags.Join)]
    [TestCase(true, false, AutoJoinPointFlags.Autosave)]
    public void OrdinaryRejoinHostRejoinAndDisabledJoinPointsKeepExistingPolicy(bool desynced, bool isHost, AutoJoinPointFlags policy)
    {
        var server = new MultiplayerServer(new ServerSettings { autoJoinPoint = policy });
        var world = server.worldData;

        world.PrepareDesyncRejoin(desynced ? world.JoinPointRevision : null, isHost);

        Assert.That(world.CreatingJoinPoint, Is.False);
        Assert.That(server.commands.SentCmds, Is.Zero);
    }

    private static void SendDebugCommand(MultiplayerServer server, byte value) =>
        server.commands.Send(CommandType.DebugTools, ScheduledCommand.NoFaction, 1, new[] { value });
}
