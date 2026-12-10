using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.Client.Patches;

namespace Multiplayer.Tests;

public class HskIngestionTaleTests
{
    [TestCase(true, true, false, true, true)]
    [TestCase(false, true, false, true, false)]
    [TestCase(true, false, false, true, false)]
    [TestCase(true, true, true, true, false)]
    [TestCase(true, true, false, false, false)]
    public void EligibilityComesFromThePawnAndItsOwnFaction(bool player, bool humanlike, bool mutant, bool secure, bool expected) =>
        Assert.That(HskIngestionTaleRules.IsColonist(player, humanlike, mutant, secure), Is.EqualTo(expected));

    [Test]
    public void RewritesTaleEligibilityAndRecordingWithoutTouchingFoodPoisoning()
    {
        var colonist = AccessTools.PropertyGetter(typeof(Fixture), nameof(Fixture.Colonist));
        var record = AccessTools.Method(typeof(Fixture), nameof(Fixture.Record));
        var sharedColonist = AccessTools.Method(typeof(Fixture), nameof(Fixture.SharedColonist));
        var sharedRecord = AccessTools.Method(typeof(Fixture), nameof(Fixture.SharedRecord));
        var poison = AccessTools.Method(typeof(Fixture), nameof(Fixture.Poison));
        var code = new[] { new CodeInstruction(OpCodes.Callvirt, colonist), new CodeInstruction(OpCodes.Call, record),
            new CodeInstruction(OpCodes.Call, poison) };
        var rewritten = HskIngestionTaleRules.Rewrite(code, colonist, record, sharedColonist, sharedRecord).ToArray();
        Assert.That(rewritten.All(instruction => instruction.opcode == OpCodes.Call), Is.True);
        Assert.That(rewritten.Select(instruction => instruction.operand), Is.EqualTo(new[] { sharedColonist, sharedRecord, poison }));
    }

    private sealed class Fixture
    {
        public bool Colonist => false;
        public static bool SharedColonist(Fixture pawn) => true;
        public static void Record() { }
        public static void SharedRecord() { }
        public static void Poison() { }
    }
}
