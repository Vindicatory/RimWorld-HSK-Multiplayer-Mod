namespace Multiplayer.Client.Patches;

internal static class HskPerformanceOptimizerPolicy
{
    internal const string AssemblyName = "PerformanceOptimizer.dll";
    internal const string ReviewedSha256 = "50CBF8E78DCC3FD2AF02F33FA054BF9E838E1C4A2EFD1BA075D860330C567AA5";

    internal static bool Allows(string typeName) => typeName is
        "PerformanceOptimizer.Optimization_PlantFallColors_GetFallColorFactor" or
        "PerformanceOptimizer.Optimization_WindManager_WindManagerTick";
}
