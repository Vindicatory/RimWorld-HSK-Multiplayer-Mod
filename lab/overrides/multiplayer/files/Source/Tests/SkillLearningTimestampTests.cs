using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.Client.Patches;

namespace Multiplayer.Tests;

public class SkillLearningTimestampTests
{
    [Test]
    public void HskEntryLabelDoesNotRedirectVanillaBranchesBackToMethodStart()
    {
        var method = new DynamicMethod("LearnFixture", typeof(int), new[] { typeof(bool) });
        var il = method.GetILGenerator();
        Label enterLearning = il.DefineLabel();
        Label reserved = default;
        Assert.That(enterLearning, Is.EqualTo(reserved));

        var branch = new CodeInstruction(OpCodes.Brtrue_S, enterLearning);
        var work = new CodeInstruction(OpCodes.Ldc_I4_1);
        work.labels.Add(enterLearning);
        var code = SkillLearningTimestampIl.ReserveDefaultLabel(new[]
        {
            new CodeInstruction(OpCodes.Ldarg_0),
            branch,
            new CodeInstruction(OpCodes.Ldc_I4_0),
            new CodeInstruction(OpCodes.Ret),
            work,
            new CodeInstruction(OpCodes.Ret)
        }, il).ToList();

        // HSK marks the entry with default(Label) after our transpiler runs.
        code[0].labels.Add(reserved);
        Assert.That(branch.operand, Is.Not.EqualTo(reserved));
        Assert.That(code.Count(instruction => instruction.labels.Contains(reserved)), Is.EqualTo(1));
        foreach (var instruction in code)
        {
            foreach (var label in instruction.labels)
                il.MarkLabel(label);
            if (instruction.operand is Label target)
                il.Emit(instruction.opcode, target);
            else
                il.Emit(instruction.opcode);
        }

        var learn = (Func<bool, int>)method.CreateDelegate(typeof(Func<bool, int>));
        Assert.That(learn(true), Is.EqualTo(1));
        Assert.That(learn(false), Is.Zero);
    }

    [Test]
    public void RemapsOnlyMatchingTargetsInSwitchTables()
    {
        var il = new DynamicMethod("SwitchFixture", typeof(void), Type.EmptyTypes).GetILGenerator();
        Label reserved = il.DefineLabel();
        Label other = il.DefineLabel();
        var lookup = new CodeInstruction(OpCodes.Switch, new[] { other, reserved, other });
        var target = new CodeInstruction(OpCodes.Ret);
        target.labels.Add(reserved);
        SkillLearningTimestampIl.ReserveDefaultLabel(new[] { lookup, target }, il);

        var remapped = (Label[])lookup.operand;
        Assert.That(remapped[1], Is.Not.EqualTo(reserved));
        Assert.That(remapped, Is.EqualTo(new[] { other, target.labels.Single(), other }));
    }
}
