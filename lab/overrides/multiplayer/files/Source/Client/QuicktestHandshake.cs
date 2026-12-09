using System;
using System.IO;
using Multiplayer.Common;

namespace Multiplayer.Client;

internal static class QuicktestHandshake
{
    internal const string FileName = "Quicktest-Ready.txt";

    internal static ServerSettings CreateServerSettings(bool fullSuite = false) => new()
    {
        gameName = "HSK Lab Quicktest",
        direct = true,
        directAddress = $"127.0.0.1:{MultiplayerServer.DefaultPort}",
        lan = false,
        debugMode = true,
        multifaction = fullSuite,
        devModeScope = DevModeScope.Everyone,
        autoJoinPoint = AutoJoinPointFlags.Join,
    };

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
