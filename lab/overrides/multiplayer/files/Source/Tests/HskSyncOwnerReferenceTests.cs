using Multiplayer.Common;
using NUnit.Framework;

namespace Tests;

public class HskSyncOwnerReferenceTests
{
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void PreservesTrailingVerbIdWhenOwnerIsUnavailable(bool ownerSent, bool ownerExists)
    {
        var serializer = new SyncSerialization(new OwnerTypes());
        serializer.RegisterForSyncWithImpl(typeof(IOwner));
        serializer.AddSerializationHook(type => type.type == typeof(Owner),
            (data, _) => data.ReadInt32() == 42 && ownerExists ? new Owner() : null,
            (data, _, _) => data.WriteInt32(42));

        var writer = new ByteWriter();
        serializer.WriteSync<IOwner>(writer, ownerSent ? new Owner() : null);
        if (ownerSent)
            writer.WriteString("verb-id");
        writer.WriteInt32(127);

        var reader = new ByteReader(writer.ToArray());
        var owner = serializer.ReadSyncWithImplementation(reader, typeof(IOwner), out bool serializedOwner);
        string? verbId = serializedOwner ? reader.ReadString() : null;

        Assert.That(serializedOwner, Is.EqualTo(ownerSent));
        Assert.That(owner != null, Is.EqualTo(ownerExists));
        Assert.That(verbId, Is.EqualTo(ownerSent ? "verb-id" : null));
        Assert.That(reader.ReadInt32(), Is.EqualTo(127));
    }

    private interface IOwner;
    private sealed class Owner : IOwner;
    private sealed class OwnerTypes : SyncTypeHelper
    {
        public override List<Type> GetImplementations(Type type) => type == typeof(IOwner) ? [typeof(Owner)] : [];
    }
}
