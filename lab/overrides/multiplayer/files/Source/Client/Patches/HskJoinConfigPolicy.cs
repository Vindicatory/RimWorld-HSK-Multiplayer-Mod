using System;

namespace Multiplayer.Client.Patches;

internal static class HskJoinConfigPolicy
{
    internal static bool IsLocalAppearance(string packageId) =>
        string.Equals(packageId, "skyarkhangel.rimthemeslite", StringComparison.OrdinalIgnoreCase);
}
