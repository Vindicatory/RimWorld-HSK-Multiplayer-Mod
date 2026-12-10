using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client;
using Multiplayer.Client.Desyncs;
using Multiplayer.Client.Patches;
using Multiplayer.Common;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Tests
{
    public class HskDesync41Tests
    {
        private readonly Harmony harmony = new("hsk-lab.tests.desync-41");

        [OneTimeSetUp]
        public void Install()
        {
            harmony.CreateClassProcessor(typeof(HskEmptyMinifiedGraphics)).Patch();
            harmony.CreateClassProcessor(typeof(HskHospitalityJobContext)).Patch();
            harmony.CreateClassProcessor(typeof(HskHospitalityJobContext.IgnoreStaleWorker)).Patch();
            harmony.CreateClassProcessor(typeof(HskSkyAiWarmup)).Patch();
        }

        [OneTimeTearDown]
        public void Uninstall() => harmony.UnpatchAll(harmony.Id);

        [TearDown]
        public void Reset()
        {
            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = false;
            Hospitality.Patches.ForbidUtility_Patch.currentToilWorker = null;
            Hospitality.Patches.ForbidUtility_Patch.IsForbidden.checkPoliticallyProper = false;
            SkyMind.Patch_Stance_Warmup_StanceTick.used = false;
        }

        [Test]
        public void BattleCandidatePoolRejectsTheAnomalyIncidentOnlyKind()
        {
            Assert.That(HskBattleEligibility.SupportsOrdinaryGeneration(new PawnKindDef()), Is.True);
            Assert.That(HskBattleEligibility.SupportsOrdinaryGeneration(new CreepJoinerFormKindDef()), Is.False);
        }

        [Test]
        public void AnEmptyMinifiedThingDoesNotEnterEitherDrawingPath()
        {
            var crate = new MinifiedThing();
            crate.DrawAt();
            crate.Print();
            Assert.That(crate.Draws, Is.Zero);

            crate.InnerThing = new Thing();
            crate.DrawAt();
            crate.Print();
            Assert.That(crate.Draws, Is.EqualTo(2));
        }

        [Test]
        public void GuestForbidRulesAreScopedToTheCurrentToilAndRestoreAfterFailure()
        {
            Client.Multiplayer.Client = new object();
            var guest = new Pawn { Hostile = true };
            var worker = new Pawn();
            Hospitality.Patches.ForbidUtility_Patch.currentToilWorker = guest;
            Assert.That(Hospitality.Patches.ForbidUtility_Patch.SetForbidden.Prefix(true), Is.True);

            var nested = new JobDriver(guest, () =>
            {
                Assert.That(Hospitality.Patches.ForbidUtility_Patch.SetForbidden.Prefix(true), Is.False);
                throw new InvalidOperationException("Simulated toil failure.");
            });
            var driver = new JobDriver(worker, () =>
            {
                Assert.Throws<InvalidOperationException>(nested.DriverTick);
                Assert.That(Hospitality.Patches.ForbidUtility_Patch.currentToilWorker, Is.SameAs(worker));
                Assert.That(Hospitality.Patches.ForbidUtility_Patch.SetForbidden.Prefix(true), Is.True);
            });

            driver.DriverTick();
            Assert.That(Hospitality.Patches.ForbidUtility_Patch.SetForbidden.Prefix(true), Is.True);
        }

        [Test]
        public void NestedSocialSearchDoesNotLeakItsTemporaryRule()
        {
            Client.Multiplayer.reloading = true;
            var guest = new Pawn { Hostile = true };
            var nurse = new JoyGiver_SocialRelax();
            nurse.TryFindIngestibleToNurse(guest, () =>
            {
                Assert.Throws<InvalidOperationException>(() => nurse.TryFindIngestibleToNurse(new Pawn(), () =>
                {
                    Assert.That(Hospitality.Patches.ForbidUtility_Patch.IsForbidden.checkPoliticallyProper, Is.False);
                    throw new InvalidOperationException("Simulated nursing search failure.");
                }));
                Assert.That(Hospitality.Patches.ForbidUtility_Patch.IsForbidden.checkPoliticallyProper, Is.True);
            });
            Assert.That(Hospitality.Patches.ForbidUtility_Patch.IsForbidden.checkPoliticallyProper, Is.False);
        }

        [Test]
        public void AToilStartedOutsideTheJobTickUsesItsOwnActor()
        {
            Client.Multiplayer.Client = new object();
            var guest = new Pawn { Hostile = true };
            var driver = new JobDriver(guest, () =>
                Assert.That(Hospitality.Patches.ForbidUtility_Patch.SetForbidden.Prefix(true), Is.False));
            driver.StartToil();
            Assert.That(Hospitality.Patches.ForbidUtility_Patch.SetForbidden.Prefix(true), Is.True);
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public void SimultaneousWarmupsUseEachTargetsPersistedCooldown(bool connected, bool reloading)
        {
            Client.Multiplayer.Client = connected ? new object() : null;
            Client.Multiplayer.reloading = reloading;
            var first = new SkyMind.Patch_Stance_Warmup_StanceTick.Target();
            var second = new SkyMind.Patch_Stance_Warmup_StanceTick.Target();
            SkyMind.Patch_Stance_Warmup_StanceTick.used = true;

            Stance_Warmup? stance = new();
            SkyMind.Patch_Stance_Warmup_StanceTick.Postfix(ref stance, first, 300, ticksLeft: 4);
            SkyMind.Patch_Stance_Warmup_StanceTick.Postfix(ref stance, second, 300, ticksLeft: 4);
            SkyMind.Patch_Stance_Warmup_StanceTick.Postfix(ref stance, first, 301, ticksLeft: 3);

            Assert.That(first.Reactions, Is.EqualTo(1));
            Assert.That(second.Reactions, Is.EqualTo(1));
        }

        [Test]
        public void SoloWarmupsRetainSkyAisOriginalLatch()
        {
            var target = new SkyMind.Patch_Stance_Warmup_StanceTick.Target();
            SkyMind.Patch_Stance_Warmup_StanceTick.used = true;
            Stance_Warmup? stance = new();
            SkyMind.Patch_Stance_Warmup_StanceTick.Postfix(ref stance, target, 300, ticksLeft: 4);
            Assert.That(target.Reactions, Is.Zero);
        }

        [Test]
        public void AnEndedWarmupDoesNotRunTheReactionOrAdvanceTheCooldown()
        {
            Client.Multiplayer.Client = new object();
            Stance_Warmup? stance = null;
            var target = new SkyMind.Patch_Stance_Warmup_StanceTick.Target();
            Assert.DoesNotThrow(() => SkyMind.Patch_Stance_Warmup_StanceTick.Postfix(ref stance, target, 300, 0));
            Assert.That(target.LastHarmTick, Is.Zero);
            Assert.That(target.Reactions, Is.Zero);
        }

        [Test]
        public void WarmupSkipsAnIncompleteTargetBeforeUpdatingItsCooldown()
        {
            var victim = new Pawn { mindState = null };
            Stance_Warmup? stance = new() { focusTarg = victim };
            var target = new SkyMind.Patch_Stance_Warmup_StanceTick.Target();
            SkyMind.Patch_Stance_Warmup_StanceTick.Postfix(ref stance, target, 300, 4);
            Assert.That(target.Reactions, Is.Zero);
            Assert.That(target.LastHarmTick, Is.Zero);
        }

        [Test]
        public void JobTraceRetainsTheAffectedPawnAndThePeerThatKeepsItsToil()
        {
            var trace = new HskJobTraceBuffer();
            for (int i = 0; i < HskJobTraceBuffer.Capacity; i++)
                trace.Add(10101, i, "old");
            for (int i = 0; i < 200; i++)
                trace.Add(10109, i, "many other pawns");
            trace.Add(10109, 25661, "Ratkin25661 still waiting in toil 5");

            Assert.That(trace.Count, Is.EqualTo(HskJobTraceBuffer.Capacity));
            var report = trace.Format(10109, 25661);
            Assert.That(report, Does.Contain("Ratkin25661 still waiting in toil 5").And.Not.Contain("old"));
            Assert.That(report.IndexOf("Ratkin", StringComparison.Ordinal), Is.LessThan(report.IndexOf("many other", StringComparison.Ordinal)));
        }

        [TestCase(ConnectionStateEnum.ClientPlaying, false, true)]
        [TestCase(ConnectionStateEnum.ClientLoading, false, false)]
        [TestCase(ConnectionStateEnum.ClientPlaying, true, false)]
        [TestCase(ConnectionStateEnum.Disconnected, false, false)]
        public void OnlyAPlayingClientCanRequestAnotherRejoin(ConnectionStateEnum state, bool simulating, bool expected) =>
            Assert.That(HskRejoinProtocol.CanRequestRejoin(state, simulating), Is.EqualTo(expected));

        [TestCase(Packets.Server_Command, true)]
        [TestCase(Packets.Server_KeepAlive, true)]
        [TestCase(Packets.Server_WorldDataStart, false)]
        [TestCase(Packets.Server_Traces, false)]
        [TestCase(Packets.Client_RequestRejoin, false)]
        public void OnlyMatchedInFlightPacketsAreRedundantBeforeTheSnapshot(Packets packet, bool expected) =>
            Assert.That(HskRejoinProtocol.ShouldIgnoreLoadingTraffic(packet, waitingForSnapshot: true), Is.EqualTo(expected));

        [TestCase(Packets.Server_TimeControl, true)]
        [TestCase(Packets.Server_KeepAlive, true)]
        [TestCase(Packets.Server_Cursor, true)]
        [TestCase(Packets.Server_Command, false)]
        [TestCase(Packets.Server_Freeze, false)]
        [TestCase(Packets.Server_Selected, false)]
        [TestCase(Packets.Server_WorldDataStart, false)]
        [TestCase(Packets.Server_WorldData, false)]
        [TestCase(Packets.Server_Traces, false)]
        public void SnapshotDownloadOnlyIgnoresUnreliableUpdatesThatCanOvertakeIt(Packets packet, bool expected) =>
            Assert.That(HskRejoinProtocol.ShouldIgnoreLoadingTraffic(packet, waitingForSnapshot: false), Is.EqualTo(expected));

        [Test]
        public void InFlightRejoinAndTelemetryLeaveTheCurrentSnapshotRequestIntact()
        {
            var previous = MultiplayerServer.instance;
            var server = MultiplayerServer.instance = new MultiplayerServer(new ServerSettings());
            try
            {
                var connection = new RecordingConnection { username = "client" };
                connection.serverPlayer = new ServerPlayer(1, connection);
                server.worldData.savedGame = Array.Empty<byte>();
                server.worldData.sessionData = Array.Empty<byte>();
                Assert.That(server.worldData.TryStartJoinPointCreation(force: true), Is.True);
                connection.ChangeState(ConnectionStateEnum.ServerLoading);
                var loading = connection.GetState<ServerLoadingState>();

                connection.HandleReceiveRaw(new ByteReader(new[] { (byte)Packets.Client_RequestRejoin }), reliable: true);
                connection.HandleReceiveRaw(new ByteReader(new[] { (byte)Packets.Client_FrameTime }), reliable: true);
                connection.HandleReceiveRaw(new ByteReader(new[] { (byte)Packets.Client_KeepAlive }), reliable: true);
                Assert.That(connection.StateObj, Is.SameAs(loading));
                Assert.That(loading!.CurrentTask!.IsCompleted, Is.False);

                server.worldData.EndJoinPointCreation();
                Assert.That(connection.State, Is.EqualTo(ConnectionStateEnum.ServerPlaying));
                var playing = connection.StateObj;
                connection.HandleReceiveRaw(new ByteReader(new[] { (byte)Packets.Client_RequestRejoin }), reliable: true);
                Assert.That(connection.StateObj, Is.SameAs(playing));
                Assert.That(connection.SnapshotStarts, Is.EqualTo(1));
            }
            finally
            {
                MultiplayerServer.instance = previous;
            }
        }

        private sealed class RecordingConnection : ConnectionBase
        {
            public int SnapshotStarts { get; private set; }
            protected override void SendRaw(byte[] raw, bool reliable = true)
            {
                if (raw[0] == (byte)Packets.Server_WorldDataStart)
                    SnapshotStarts++;
            }

            public override void Close(MpDisconnectReason reason, byte[]? data = null) =>
                Assert.Fail($"Unexpected disconnect: {reason}");
        }
    }
}

namespace Verse.AI
{
    internal class JobDriver(Pawn worker, Action action)
    {
        public readonly Pawn pawn = worker;
        public Job job = null!;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public void DriverTick()
        {
            Hospitality.Patches.ForbidUtility_Patch.currentToilWorker = pawn;
            action();
        }

        internal void StartToil() => TryActuallyStartNextToil();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TryActuallyStartNextToil() => action();
    }
}

namespace Verse
{
    internal sealed class CreepJoinerFormKindDef : PawnKindDef { }
    internal class Verb
    {
        public Thing Caster;
        public bool IsMeleeAttack;
        public string LoadId = "verb";
        public string GetUniqueLoadID() => LoadId;
    }
    internal class Stance_Busy { public Verb? verb = new(); public LocalTargetInfo focusTarg; }
    internal sealed class Stance_Warmup : Stance_Busy { }
}

namespace RimWorld
{
    internal sealed class MinifiedThing
    {
        public Thing? InnerThing;
        public int Draws;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal void DrawAt() => Draws += InnerThing!.def == null ? 0 : 1;

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal void Print() => Draws += InnerThing!.def == null ? 0 : 1;
    }

    internal sealed class JoyGiver_SocialRelax
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal void TryFindIngestibleToNurse(Pawn pawn, Action search)
        {
            if (pawn.Hostile)
                Hospitality.Patches.ForbidUtility_Patch.IsForbidden.checkPoliticallyProper = true;
            search();
            Hospitality.Patches.ForbidUtility_Patch.IsForbidden.checkPoliticallyProper = false;
        }
    }
}

namespace SkyMind
{
    internal static class Patch_Stance_Warmup_StanceTick
    {
        public static bool used;

        internal sealed class Target
        {
            public int LastHarmTick;
            public int Reactions;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Postfix(ref Stance_Warmup? stance, Target target, int ticksGame, int ticksLeft)
        {
            if (!used)
            {
                if (ticksGame - target.LastHarmTick > 170 && stance!.verb != null)
                {
                    target.LastHarmTick = ticksGame;
                    target.Reactions++;
                }
                used = true;
            }
            if (ticksLeft <= 0)
                used = false;
        }
    }
}

namespace Hospitality.Patches
{
    internal static class ForbidUtility_Patch
    {
        public static Pawn? currentToilWorker;

        public static class IsForbidden
        {
            public static bool checkPoliticallyProper;
        }

        public static class SetForbidden
        {
            [MethodImpl(MethodImplOptions.NoInlining)]
            public static bool Prefix(bool value) => !value || currentToilWorker?.Hostile != true;
        }
    }
}
