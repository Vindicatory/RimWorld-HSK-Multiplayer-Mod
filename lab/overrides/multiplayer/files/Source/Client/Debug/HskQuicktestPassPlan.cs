using System;
using System.Collections.Generic;
using System.Linq;

namespace Multiplayer.Client;

internal static class HskQuicktestPassPlan
{
    internal const string FileName = "Quicktest-SkipPassed.txt";
    internal const string SourcePath = "Source/Client/Debug/HskQuicktestPassPlan.cs";

    internal static IEnumerable<string> Encode(string token, IEnumerable<string> names) =>
        names.Prepend($"HSK_SKIP_PASSED {token}");

    internal static IEnumerable<string> Read(string token, string[] lines) =>
        lines.FirstOrDefault() == $"HSK_SKIP_PASSED {token}" ? lines.Skip(1) : Array.Empty<string>();
}
