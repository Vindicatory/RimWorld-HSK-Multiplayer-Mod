using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using PerformanceOptimizer;

namespace Multiplayer.Tests
{
    public class HskDrugPolicyCacheTests
    {
        private readonly Harmony harmony = new("hsk-lab.tests.drug-policy-cache");

        [OneTimeSetUp]
        public void InstallPatches()
        {
            harmony.CreateClassProcessor(typeof(HskDrugPolicyCachePatch.Read)).Patch();
            harmony.CreateClassProcessor(typeof(HskDrugPolicyCachePatch.Write)).Patch();
        }

        [OneTimeTearDown]
        public void RemovePatches() => harmony.UnpatchAll(harmony.Id);

        [TearDown]
        public void ClearSession()
        {
            Client.Multiplayer.Client = null;
            Client.Multiplayer.reloading = false;
        }

        [TestCase(true, false, false)]
        [TestCase(false, true, false)]
        [TestCase(false, false, true)]
        public void MultiplayerEvaluatesTheLivePolicyEvenWithOppositeLocalCacheEntries(bool connected, bool loading, bool solo)
        {
            Client.Multiplayer.Client = connected ? new object() : null;
            Client.Multiplayer.reloading = loading;
            var host = Evaluate(cached: true);
            var client = Evaluate(cached: false);

            Assert.That(host, Is.EqualTo(solo ? (true, 0) : (false, 1)));
            Assert.That(client, Is.EqualTo(solo ? (false, 0) : (false, 1)));
        }

        private static (bool Result, int Draws) Evaluate(bool cached)
        {
            bool result = false;
            int draws = 0;
            if (Optimization_PawnUtility_IsTeetotaler.Prefix(cached, out var state, ref result))
                draws++;
            Optimization_PawnUtility_IsTeetotaler.Postfix(state);
            return (result, draws);
        }
    }
}

namespace PerformanceOptimizer
{
    internal static class Optimization_PawnUtility_IsTeetotaler
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Prefix(bool cached, out object? state, ref bool result)
        {
            state = new object();
            result = cached;
            return false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Postfix(object? state) => ArgumentNullException.ThrowIfNull(state);
    }
}
