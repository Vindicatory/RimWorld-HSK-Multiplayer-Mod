namespace Multiplayer.Client;

internal sealed class HskHaulProgress
{
    internal const int TickBudget = 600;
    private int? inventoryTick;

    internal int? InventoryTick => inventoryTick;

    internal string Observe(int elapsed, bool inInventory, bool inStockpile, bool destroyed)
    {
        if (destroyed)
            return "target-destroyed";
        if (inInventory)
            inventoryTick ??= elapsed;
        if (inStockpile)
            return inventoryTick < elapsed ? "delivered" : "delivered-without-inventory-haul";
        if (elapsed >= TickBudget)
            return inventoryTick.HasValue ? "unload-timeout" : "pickup-timeout";
        return null;
    }
}
