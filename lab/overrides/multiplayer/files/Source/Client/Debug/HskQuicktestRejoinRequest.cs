using System;
using System.Globalization;
using System.Linq;

namespace Multiplayer.Client;

internal sealed record HskQuicktestRejoinRequest(int Attempt, string FailedCase, string[] Reported)
{
    internal string Encode() => string.Join("\n", new[]
    {
        Attempt.ToString(CultureInfo.InvariantCulture), FailedCase, string.Join(",", Reported),
    });

    internal static bool TryDecode(string data, int expectedAttempt, out HskQuicktestRejoinRequest request)
    {
        request = null!;
        if (data == null) return false;
        var fields = data.Split('\n');
        if (fields.Length != 3 || !int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out int attempt) ||
            attempt != expectedAttempt || attempt < 0)
            return false;
        request = new HskQuicktestRejoinRequest(attempt, fields[1],
            fields[2].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray());
        return true;
    }
}
