using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;

namespace Multiplayer.Tests
{
    public class HskPerformanceOptimizerTests
    {
        private const string Wind = "PerformanceOptimizer.Optimization_WindManager_WindManagerTick";
        private const string FallColors = "PerformanceOptimizer.Optimization_PlantFallColors_GetFallColorFactor";

        [TestCase(Wind, true, true, true)]
        [TestCase(FallColors, true, true, true)]
        [TestCase(Wind, true, false, false)]
        [TestCase(Wind, false, true, false)]
        [TestCase("PerformanceOptimizer.Optimization_Pawn_DrawPos", true, true, false)]
        [TestCase("NewOptimizer.Optimization_Visual", true, true, false)]
        public void OnlyRequestedGraphicsOptionsFromTheReviewedAssemblyAreAllowed(
            string option, bool requested, bool reviewed, bool expected) =>
            Assert.That(HskPerformanceOptimizerIsolation.LimitSetting(requested, option, reviewed), Is.EqualTo(expected));

        [Test]
        public void ApplyingOrResettingAnUnreviewedOptimizerUninstallsItsPatches()
        {
            var harmony = new Harmony("hsk.tests.optimizer.apply");
            try
            {
                harmony.CreateClassProcessor(typeof(HskPerformanceOptimizerIsolation.ApplyOptimization)).Patch();
                var option = new PerformanceOptimizer.Optimization_WindManager_WindManagerTick();
                option.Apply();
                Assert.That(option.Installed, Is.False);
                option.ResetAndApply();
                Assert.That(option.Installed, Is.False);
            }
            finally
            {
                harmony.UnpatchAll(harmony.Id);
            }
        }

        [Test]
        public void OverviewLetterIsSuppressedEvenWithAnUnseenLocalSetting()
        {
            var harmony = new Harmony("hsk.tests.optimizer.letter");
            try
            {
                harmony.CreateClassProcessor(typeof(HskPerformanceOptimizerIsolation.OverviewLetter)).Patch();
                PerformanceOptimizer.Map_FinalizeInit.Postfix();
                Assert.That(PerformanceOptimizer.Map_FinalizeInit.Letters, Is.Zero);
            }
            finally
            {
                harmony.UnpatchAll(harmony.Id);
            }
        }

        [Test]
        public void OptimizerStartupRemovesOnlyItsOwnAllowToolExceptionHandler()
        {
            var optimizer = new Harmony("hsk.tests.optimizer.external");
            var harmony = new Harmony("hsk.tests.optimizer.registration");
            try
            {
                var target = AccessTools.DeclaredMethod(typeof(AllowTool.Context.DesignatorContextMenuController), "RegisterReverseDesignatorPair");
                var optimizerFinalizer = AccessTools.DeclaredMethod(typeof(PerformanceOptimizer.ModCompatUtility), "Finalizer");
                var otherFinalizer = AccessTools.DeclaredMethod(typeof(HskPerformanceOptimizerTests), nameof(OtherFinalizer));
                optimizer.Patch(target, finalizer: new HarmonyMethod(optimizerFinalizer));
                harmony.Patch(target, finalizer: new HarmonyMethod(otherFinalizer));
                harmony.CreateClassProcessor(typeof(HskPerformanceOptimizerIsolation.AllowToolRegistration)).Patch();

                PerformanceOptimizer.PerformanceOptimizerSettings.Initialize();

                Assert.That(Harmony.GetPatchInfo(target).Finalizers.Select(patch => patch.PatchMethod), Is.EqualTo(new[] { otherFinalizer }));
            }
            finally
            {
                harmony.UnpatchAll(harmony.Id);
                optimizer.UnpatchAll(optimizer.Id);
            }
        }

        private static Exception? OtherFinalizer(Exception? __exception) => __exception;
    }
}

namespace PerformanceOptimizer
{
    internal abstract class Optimization
    {
        protected bool enabled = true;
        public bool Installed = true;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public virtual void Apply() => Installed = enabled;

        public void ResetAndApply()
        {
            enabled = true;
            Apply();
        }
    }

    internal sealed class Optimization_WindManager_WindManagerTick : Optimization { }

    internal static class Map_FinalizeInit
    {
        public static int Letters;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Postfix() => Letters++;
    }

    internal static class PerformanceOptimizerSettings
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Initialize() { }
    }

    internal static class ModCompatUtility
    {
        public static Exception? Finalizer(Exception? __exception) => null;
    }
}

namespace AllowTool.Context
{
    internal static class DesignatorContextMenuController
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void RegisterReverseDesignatorPair() { }
    }
}
