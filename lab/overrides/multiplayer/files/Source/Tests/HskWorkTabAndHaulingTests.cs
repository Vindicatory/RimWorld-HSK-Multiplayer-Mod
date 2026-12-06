using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;
using RimWorld;
using Verse;

namespace Multiplayer.Tests
{
    public class HskWorkTabAndHaulingTests
    {
        [Test]
        public void WorkTabRegistersAllUiPriorityOverloadsAndTheGlobalToggleInOrder()
        {
            var methods = HskWorkTabCommands.Resolve(typeof(PriorityExtensions), typeof(PriorityManager)).ToArray();
            Assert.That(methods, Has.Length.EqualTo(5));
            Assert.That(methods.Select(method => method.Name), Is.EqualTo(new[]
                { "SetPriority", "SetPriority", "SetPriority", "SetPriority", "set_ShowPriorities" }));
            Assert.That(methods.Take(4).Select(method => method.GetParameters()[1].ParameterType),
                Is.EqualTo(new[] { typeof(WorkTypeDef), typeof(WorkTypeDef), typeof(WorkGiverDef), typeof(WorkGiverDef) }));
            Assert.That(methods.Take(4).Select(method => method.GetParameters()[3].ParameterType),
                Is.EqualTo(new[] { typeof(List<int>), typeof(int), typeof(List<int>), typeof(int) }));
            Assert.That(HskWorkTabCommands.Resolve(null, null), Is.Empty);
        }

        [Test]
        public void TargetsThePawnPresetMenuWithoutSelectingUnrelatedLocalUi()
        {
            var menu = HskWorkTabCommands.LocalPresetMenu(typeof(PriorityManager));
            Assert.That(menu.GetParameters().Select(parameter => parameter.ParameterType), Is.EqualTo(new[] { typeof(Pawn) }));
            Assert.That(menu.Name, Is.EqualTo("FavouriteFloatMenuFor"));
        }

        [Test]
        public void RemovesOpportunisticHaulingHooksWithoutRemovingOtherOwners()
        {
            var whileUp = new Harmony(HskWhileYoureUpCompatibility.Owner);
            var regularHauling = new Harmony("hsk.tests.regular-hauling");
            var target = AccessTools.DeclaredMethod(typeof(HskWorkTabAndHaulingTests), nameof(ChooseHaul));
            var opportunity = AccessTools.DeclaredMethod(typeof(HskWorkTabAndHaulingTests), nameof(Opportunity));
            var regular = AccessTools.DeclaredMethod(typeof(HskWorkTabAndHaulingTests), nameof(Regular));
            try
            {
                whileUp.Patch(target, postfix: new HarmonyMethod(opportunity));
                regularHauling.Patch(target, postfix: new HarmonyMethod(regular));
                Assert.That(ChooseHaul(), Is.EqualTo(111));

                Assert.That(HskWhileYoureUpCompatibility.RemoveLocalSimulationHooks(regularHauling), Is.EqualTo(1));
                Assert.That(ChooseHaul(), Is.EqualTo(11));
                Assert.That(HskWhileYoureUpCompatibility.RemoveLocalSimulationHooks(regularHauling), Is.Zero);
            }
            finally
            {
                whileUp.UnpatchAll(whileUp.Id);
                regularHauling.UnpatchAll(regularHauling.Id);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int ChooseHaul() => 1;
        private static void Opportunity(ref int __result) => __result += 100;
        private static void Regular(ref int __result) => __result += 10;

        private static class PriorityExtensions
        {
            public static void SetPriority(Pawn pawn, WorkTypeDef work, int priority, List<int> hours) { }
            public static void SetPriority(Pawn pawn, WorkGiverDef work, int priority, List<int> hours) { }
            public static void SetPriority(Pawn pawn, WorkTypeDef work, int priority, int hour, bool recache) { }
            public static void SetPriority(Pawn pawn, WorkGiverDef work, int priority, int hour, bool recache) { }
            public static void SetPriority(Pawn pawn, WorkTypeDef work, int priority) { }
        }

        private static class PriorityManager
        {
            public static bool ShowPriorities { get; set; }
            public static void FavouriteFloatMenuFor(Pawn pawn) { }
            public static void FavouriteFloatMenuFor() { }
        }
    }
}

namespace Verse
{
    internal sealed class WorkTypeDef { }
}

namespace RimWorld
{
    internal sealed class WorkGiverDef { }
}

