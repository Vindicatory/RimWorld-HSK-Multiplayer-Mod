namespace Multiplayer.Client;

internal sealed class HskHaulProgress
{
    internal const int TickBudget = 600;
    private int? inventoryTick;

    internal int? InventoryTick => inventoryTick;

    internal string Observe(int elapsed, bool inInventory, bool inStockpile, bool destroyed,
        bool haulerIncapacitated = false, bool working = false, bool runTimedOut = false)
    {
        if (destroyed)
            return "target-destroyed";
        if (inInventory)
            inventoryTick ??= elapsed;
        if (inStockpile)
            return inventoryTick < elapsed ? "delivered" : "delivered-without-inventory-haul";
        if (haulerIncapacitated)
            return "hauler-incapacitated";
        if (elapsed >= TickBudget && (runTimedOut || (!working && elapsed - (inventoryTick ?? 0) >= TickBudget)))
            return inventoryTick.HasValue ? "unload-timeout" : "pickup-timeout";
        return null;
    }

    internal static string DiagnoseTimeout(string timeout, bool storageValid, bool elsewhere, bool fled = false)
    {
        if (!storageValid) return "storage-unavailable";
        if (fled) return "haul-interrupted-by-fleeing";
        return timeout == "unload-timeout" && elsewhere ? "cargo-outside-stockpile" : timeout;
    }
}
