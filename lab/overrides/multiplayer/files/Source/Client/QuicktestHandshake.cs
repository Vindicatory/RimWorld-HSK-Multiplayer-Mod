using System;
using System.IO;
using Multiplayer.Common;

namespace Multiplayer.Client;

internal static class QuicktestHandshake
{
    internal const string FileName = "Quicktest-Ready.txt";
    internal const AutoJoinPointFlags AutomaticJoinPoints = AutoJoinPointFlags.Join;

    internal static void Publish(string path, string token) => File.WriteAllText(path, token + "\n");

    internal static bool IsReady(string path, string token)
    {
        try
        {
            return string.Equals(File.ReadAllText(path).TrimEnd('\r', '\n'), token, StringComparison.Ordinal);
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            return false;
        }
    }
}
