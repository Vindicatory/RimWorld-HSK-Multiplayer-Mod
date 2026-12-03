namespace Multiplayer.Client.Patches;

internal static class HskRecordedDesyncFixes
{
    internal static bool AllowsWreckSalvage(string defName, bool isHskWreck, bool deconstructible, bool claimable) =>
        isHskWreck && deconstructible && !claimable && defName is "ShipWreckLanded" or "DropPodLanded";
}
