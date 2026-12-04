using Multiplayer.API;
using Multiplayer.Client;
using Multiplayer.Common;

namespace Multiplayer.Tests;

public class SyncRegistryFingerprintTests
{
    [Test]
    public void ACommandIdResolvingToADifferentOperationRejectsTheJoin()
    {
        var host = Fingerprint(new[] { "0:SelectAmmo", "1:FireMode" });
        var client = Fingerprint(new[] { "0:FireMode", "1:SelectAmmo" });
        Assert.That(host.Mismatch(client), Does.Contain("commands differ"));
    }

    [Test]
    public void TwoPeersWithTheSameFailedRegistrationStillCannotJoin()
    {
        var broken = Fingerprint(new[] { "0:SelectAmmo" }, ready: false);
        Assert.That(broken.Mismatch(broken), Does.Contain("startup patches"));
    }

    [Test]
    public void DetectsDifferentWorkerCodeAndWorkerPrecedenceForTheSameType()
    {
        var host = new SyncWorkerDictionaryTree();
        host.Add<int>(First);
        host.Add<int>(Second);
        var remote = new SyncWorkerDictionaryTree();
        remote.Add<int>(Second);
        remote.Add<int>(First);

        var expected = SyncRegistryFingerprint.Create(Array.Empty<string>(), host.DescribeRegistrations(), true);
        var actual = SyncRegistryFingerprint.Create(Array.Empty<string>(), remote.DescribeRegistrations(), true);

        Assert.That(expected.Mismatch(actual), Does.Contain("serializers differ"));
        Assert.That(expected.Mismatch(expected), Is.Null);
    }

    [Test]
    public void ExplicitWorkerKeyInsertionOrderDoesNotChangeItsDictionaryFingerprint()
    {
        var host = new SyncWorkerDictionaryTree();
        host.Add<int>(First);
        host.Add<short>(Other);
        var client = new SyncWorkerDictionaryTree();
        client.Add<short>(Other);
        client.Add<int>(First);

        Assert.That(client.DescribeRegistrations(), Is.EqualTo(host.DescribeRegistrations()));
    }

    [Test]
    public void PreservesThePublicSingleArgumentWorkerRegistrationSignature()
    {
        var overload = typeof(SyncWorkerEntry).GetMethods().Single(method => method.Name == "Add" && method.IsGenericMethod);
        Assert.That(overload.GetParameters(), Has.Length.EqualTo(1));
    }

    [Test]
    public void FingerprintRoundTripsWithServerInitDataAndStandaloneJoinData()
    {
        var registry = Fingerprint(new[] { "0:SelectAmmo" });
        var init = new ServerInitData(new byte[] { 3 }, "1.5.4409", new() { 2 }, new() { 3 },
            (RoundModeEnum.ToNearest, RoundModeEnum.ToNearest), new() { ["ThingDef"] = new DefInfo { count = 3, hash = 4 } }, registry);
        var decoded = ServerInitData.Deserialize(new ByteReader(ServerInitData.Serialize(init)));
        Assert.That(decoded.Registry, Is.EqualTo(registry));
        Assert.That(decoded.DefInfos["ThingDef"].hash, Is.EqualTo(4));
        Assert.That(decoded.HostOnlySyncCmds, Is.EqualTo(new[] { 3 }));

        var writer = new ByteWriter();
        registry.Write(writer);
        writer.WriteInt32(17);
        var reader = new ByteReader(writer.ToArray());
        Assert.That(SyncRegistryFingerprint.Read(reader), Is.EqualTo(registry));
        Assert.That(reader.ReadInt32(), Is.EqualTo(17));
    }

    [Test]
    public void ServerInitDataPreservesTheFullGameVersionAndRevision()
    {
        const string gameVersion = "1.5.4409 rev1120";
        var original = new ServerInitData(new byte[] { 1, 2 }, gameVersion, new(), new(), default, new(),
            Fingerprint(Array.Empty<string>()));
        Assert.That(ServerInitData.Deserialize(new ByteReader(ServerInitData.Serialize(original))).RwVersion,
            Is.EqualTo(gameVersion));
    }

    private static SyncRegistryFingerprint Fingerprint(string[] commands, bool ready = true) =>
        SyncRegistryFingerprint.Create(commands, Array.Empty<string>(), ready);

    private static void First(SyncWorker sync, ref int value) => sync.Bind(ref value);
    private static void Second(SyncWorker sync, ref int value) => sync.Bind(ref value);
    private static void Other(SyncWorker sync, ref short value) => sync.Bind(ref value);
}
