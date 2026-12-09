using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.Client;
using NUnit.Framework;

namespace Tests;

public class HskReplayRecoveryTests
{
    [Test]
    public void AnimaSetupReservesTheFullGrassCountAndKeepsTheLinkingCellClear()
    {
        var plan = new HskFixtureFootprint<int>((cell, _) => cell != 7);
        var access = new[] { 0, 1 };
        Assert.That(plan.ReserveCluster(access, new[] { 2, 7 }, 2), Is.Null);
        Assert.That(plan.ReserveCluster(access, new[] { 0, 1, 2, 7, 3 }, 2), Is.EqualTo(new[] { 2, 3 }));
        Assert.That(plan.TryReserve(new[] { 1 }), Is.False);
    }

    [Test]
    public void CarrySetupReleasesOnlyReservationsOnItsOwnMapAndFixture()
    {
        var map = new object();
        Assert.That(HskReplayCompatibility.CanResetFixtureReservation(true, map, map), Is.True);
        Assert.That(HskReplayCompatibility.CanResetFixtureReservation(false, map, map), Is.False);
        Assert.That(HskReplayCompatibility.CanResetFixtureReservation(true, map, new object()), Is.False);
        Assert.That(HskReplayCompatibility.CanResetFixtureReservation<object>(true, null, null), Is.False);
    }

    [Test]
    public void TargetingFixturesRetryAnAdjacentPairWithoutReusingOccupiedCells()
    {
        var plan = new HskFixtureFootprint<int>((cell, _) => cell is >= 0 and <= 6 && cell != 1);
        var candidates = Enumerable.Range(0, 6);
        int[] Neighbors(int cell) => new[] { cell + 1, cell - 1 };
        Assert.That(plan.ReserveAdjacentPair(candidates, Neighbors), Is.EqualTo(new[] { 2, 3 }));
        Assert.That(plan.ReserveAdjacentPair(candidates, Neighbors), Is.EqualTo(new[] { 4, 5 }));
        Assert.That(plan.ReserveAdjacentPair(candidates, Neighbors), Is.Empty);
    }

    [Test]
    public void OpenQuicktestDialogCanReplayWithAnUnrelatedDialogAlreadyOpen()
    {
        var story = new object();
        var fixture = new object();
        Assert.That(HskReplayCompatibility.OpenFixtureOrCurrent(new[] { story, fixture }, fixture, () => story), Is.SameAs(fixture));
        Assert.That(HskReplayCompatibility.OpenFixtureOrCurrent(new[] { story }, fixture, () => story), Is.SameAs(story));
    }

    [TestCase(1, true)]
    [TestCase(2, false)]
    public void MatchingZoneGuardsOnlyCellsTheDesignatorWouldTouch(int occupied, bool safe)
    {
        Assert.That(HskReplayCompatibility.TryGetNewZoneCells(new[] { 1, 2, 3 }, cell => cell > 1,
            cell => cell == occupied, out var expected), Is.EqualTo(safe));
        Assert.That(expected, Is.EquivalentTo(new[] { 2, 3 }));
    }

    [Test]
    public void ReplacedLauncherButtonExercisesItsRegisteredCallbackOnlyAtAnAllowedPort()
    {
        Action native = () => { };
        Action replay = () => { };
        Assert.That(HskReplayCompatibility.NativeOrReplacedControl(native, false, true, replay), Is.SameAs(native));
        Assert.That(HskReplayCompatibility.NativeOrReplacedControl(native, true, true, replay), Is.Null);
        Assert.That(HskReplayCompatibility.NativeOrReplacedControl(null, false, false, replay), Is.Null);
        Assert.That(HskReplayCompatibility.NativeOrReplacedControl(null, false, true, replay), Is.SameAs(replay));
    }

    [TestCase(true, true, true, true)]
    [TestCase(true, true, false, false)]
    [TestCase(true, false, true, false)]
    [TestCase(false, false, false, true)]
    public void FixtureAccessAcceptsWalkableSeatsInsideTheOccupiedRectangle(bool inside, bool native, bool passable, bool expected) =>
        Assert.That(HskFixtureFootprint<int>.UsableAccessCell(inside, native, passable), Is.EqualTo(expected));

    private class BaseEffect
    {
        public virtual void ConfirmationDialog(int target, Action confirm) { }
        public void ConfirmationDialog(int target) { }
    }

    private sealed class InheritedEffect : BaseEffect { }

    private sealed class OverrideEffect : BaseEffect
    {
        public override void ConfirmationDialog(int target, Action confirm) { }
    }

    [Test]
    public void InheritedCommandUsesTheRegisteredImplementationButAnOverrideOrOverloadDoesNot()
    {
        var args = new[] { typeof(int), typeof(Action) };
        var method = typeof(BaseEffect).GetMethod("ConfirmationDialog", args)!;
        Assert.That(HskReplayCompatibility.SameImplementation(typeof(InheritedEffect).GetMethod(method.Name, args), method), Is.True);
        Assert.That(HskReplayCompatibility.SameImplementation(typeof(OverrideEffect).GetMethod(method.Name, args), method), Is.False);
        Assert.That(HskReplayCompatibility.SameImplementation(typeof(BaseEffect).GetMethod(method.Name, new[] { typeof(int) }), method), Is.False);
    }

    [Test]
    public void RitualReplayResolvesTheGameCallbackOverloadAndRespectsOverrides()
    {
        Assert.That(HskReplayCompatibility.RitualConfirmation(typeof(InheritedEffect), typeof(int)).DeclaringType,
            Is.EqualTo(typeof(BaseEffect)));
        Assert.That(HskReplayCompatibility.RitualConfirmation(typeof(OverrideEffect), typeof(int)).DeclaringType,
            Is.EqualTo(typeof(OverrideEffect)));
    }

    [Test]
    public void UnassignmentResolvesAnOwnerFromThePublicAssignmentViewById()
    {
        var owner = new Assignment(12);
        var publicAssignments = new[] { new Assignment(8), owner };
        Assert.That(HskReplayCompatibility.ResolveAssignment(publicAssignments, 12, pawn => pawn.Id), Is.SameAs(owner));
        Assert.That(HskReplayCompatibility.ResolveAssignment(publicAssignments, 42, pawn => pawn.Id), Is.Null);
    }

    [Test]
    public void MatchingZonesMaySplitTheAreaButMustCoverEachCellExactlyOnce()
    {
        var expected = new HashSet<int> { 1, 2, 5, 6 };
        Assert.That(HskReplayCompatibility.ZonesMatchCells(expected, new[] { new[] { 5, 6 }, new[] { 2, 1 } }), Is.True);
        Assert.That(HskReplayCompatibility.ZonesMatchCells(expected, new[] { new[] { 1, 2 }, new[] { 5 } }), Is.False);
        Assert.That(HskReplayCompatibility.ZonesMatchCells(expected, new[] { new[] { 1, 2, 3 }, new[] { 5, 6 } }), Is.False);
        Assert.That(HskReplayCompatibility.ZonesMatchCells(expected, new[] { new[] { 1, 2 }, new[] { 2, 5, 6 } }), Is.False);
    }

    [Test]
    public void ReloadRebuildDefersBothInteractionCellReadsAndPreservesAmmoTravel()
    {
        var code = ReloadBody();
        Assert.That(HskCeReloadPath.Rewrite(code, Interaction, Goto, Deferred), Is.True);
        Assert.That(code.Count(instruction => instruction.Calls(Interaction)), Is.Zero);
        Assert.That(code.Count(instruction => instruction.Calls(Goto)), Is.EqualTo(1));
        Assert.That(code.Count(instruction => instruction.Calls(Deferred)), Is.EqualTo(1));
    }

    [Test]
    public void ReloadRebuildLeavesUnknownIteratorLayoutsUntouched()
    {
        var code = ReloadBody();
        code[7].opcode = OpCodes.Ldc_I4_2;
        Assert.That(HskCeReloadPath.Rewrite(code, Interaction, Goto, Deferred), Is.False);
        Assert.That(code.Count(instruction => instruction.Calls(Interaction)), Is.EqualTo(2));
        Assert.That(code.Count(instruction => instruction.Calls(Deferred)), Is.Zero);
    }

    private sealed record Assignment(int Id);

    private sealed class Loader { public Assignment? Ammo; }

    [Test]
    public void AutoloaderRestoresOnlyItsOwnAmmoComponentBeforeSpawn()
    {
        var cache = typeof(Loader).GetField(nameof(Loader.Ammo))!;
        var component = new Assignment(4);
        var loader = new Loader { Ammo = null };
        HskCeReloadPath.RestoreSpawnCache(loader, cache, new object[] { new object() });
        Assert.That(loader.Ammo, Is.Null);
        HskCeReloadPath.RestoreSpawnCache(loader, cache, new object[] { new object(), component });
        HskCeReloadPath.RestoreSpawnCache(loader, cache, new object[] { new Assignment(5) });
        Assert.That(loader.Ammo, Is.SameAs(component));
    }
    private static readonly MethodInfo Interaction = AccessTools.DeclaredMethod(typeof(HskReplayRecoveryTests), nameof(ReadCell));
    private static readonly MethodInfo Goto = AccessTools.DeclaredMethod(typeof(HskReplayRecoveryTests), nameof(GotoCell));
    private static readonly MethodInfo Deferred = AccessTools.DeclaredMethod(typeof(HskReplayRecoveryTests), nameof(DeferredGoto));

    private static int ReadCell() => 0;
    private static void GotoCell(int cell, int mode) { }
    private static void DeferredGoto(object target, int mode) { }

    private static List<CodeInstruction> ReloadBody() => new()
    {
        new(OpCodes.Ldc_I4_0),
        new(OpCodes.Ldc_I4_2),
        new(OpCodes.Call, Goto),
        new(OpCodes.Ldnull),
        new(OpCodes.Callvirt, Interaction),
        new(OpCodes.Pop),
        new(OpCodes.Callvirt, Interaction),
        new(OpCodes.Ldc_I4_1),
        new(OpCodes.Call, Goto),
    };
}
