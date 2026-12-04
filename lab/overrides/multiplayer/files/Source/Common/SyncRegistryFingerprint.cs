using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;

namespace Multiplayer.Common;

public sealed record SyncRegistryFingerprint(string Commands, string Serializers, bool Ready)
{
    public static SyncRegistryFingerprint Create(IEnumerable<string> commands, IEnumerable<string> serializers, bool ready) =>
        new(Hash(commands), Hash(serializers), ready);

    public string? Mismatch(SyncRegistryFingerprint remote)
    {
        if (!Ready || !remote.Ready)
            return "Multiplayer startup patches or required sync registrations failed. Check Player.log on both peers.";
        if (!StringComparer.Ordinal.Equals(Commands, remote.Commands))
            return "Registered Multiplayer commands differ. Compare the command registry hashes in Player.log on both peers.";
        if (!StringComparer.Ordinal.Equals(Serializers, remote.Serializers))
            return "Registered Multiplayer serializers differ. Compare the serializer registry hashes in Player.log on both peers.";
        return null;
    }

    public void Write(ByteWriter writer)
    {
        writer.WriteString(Commands);
        writer.WriteString(Serializers);
        writer.WriteBool(Ready);
    }

    public static SyncRegistryFingerprint Read(ByteReader reader) =>
        new(reader.ReadString(64), reader.ReadString(64), reader.ReadBool());

    public static string DescribeType(Type? type) => type?.AssemblyQualifiedName ?? type?.ToString() ?? "-";

    public static string DescribeMethod(MethodBase method)
    {
        string generics = method.IsGenericMethod ? string.Join(",", method.GetGenericArguments().Select(DescribeType)) : "";
        string arguments = string.Join(",", method.GetParameters().Select(parameter => DescribeType(parameter.ParameterType)));
        string result = method is MethodInfo info ? DescribeType(info.ReturnType) : "-";
        return $"{DescribeType(method.DeclaringType)}::{method.Name}<{generics}>({arguments}):{result}";
    }

    public static string DescribeDelegate(Delegate? callback) => callback == null ? "-" :
        string.Join("|", callback.GetInvocationList().Select(item => DescribeMethod(item.Method)));

    private static string Hash(IEnumerable<string> entries)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
            foreach (var entry in entries)
                writer.Write(entry);
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(stream.ToArray())).Replace("-", "");
    }
}
