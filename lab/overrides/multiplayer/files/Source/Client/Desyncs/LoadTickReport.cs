using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Multiplayer.Client.Desyncs;

internal static class LoadTickReport
{
    public static (int Count, string Membership, string Order) Fingerprint(int[] ids)
    {
        return (ids.Length, Hash(ids.OrderBy(id => id).Select(Invariant)), Hash(ids.Select(Invariant)));
    }

    private static string Invariant(int number) => number.ToString(CultureInfo.InvariantCulture);

    public static string Hash(IEnumerable<string> entries)
    {
        using var sha = SHA256.Create();
        byte[] bytes = Encoding.UTF8.GetBytes(string.Join("\n", entries));
        return System.BitConverter.ToString(sha.ComputeHash(bytes), 0, 8).Replace("-", "");
    }

    public static string Format(IReadOnlyDictionary<int, string> maps)
    {
        if (maps == null || maps.Count == 0)
            return string.Empty;

        return "\n\n=== Before the first map tick after load ===\n"
            + string.Join("\n", maps.OrderBy(map => map.Key).Select(map => map.Value));
    }
}
