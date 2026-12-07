using Mono.Cecil;
using Mono.Cecil.Cil;
using MultiplayerLoader;
using NUnit.Framework;

namespace HskLab.Tests;

public class RitualRoleReplayTests
{
    [Test]
    public void AllAutoAssignmentBranchesUseOneSnapshotFromTheReplayedWidget()
    {
        using var module = ModuleDefinition.CreateModule("RitualRoleFixture", ModuleKind.Dll);
        var widget = new TypeDefinition("Fixture", "Widget", TypeAttributes.Class, module.TypeSystem.Object);
        module.Types.Add(widget);
        var cache = new FieldDefinition("rolesGroupedTmp", FieldAttributes.Static, module.TypeSystem.Object);
        widget.Fields.Add(cache);
        var command = new MethodDefinition("TryAssignAnyRole", MethodAttributes.Private, module.TypeSystem.Object);
        widget.Methods.Add(command);
        var previousRead = Instruction.Create(OpCodes.Ldsfld, cache);
        var alternateRead = Instruction.Create(OpCodes.Ldsfld, cache);
        var branch = Instruction.Create(OpCodes.Brtrue_S, alternateRead);
        foreach (var instruction in new[] { previousRead, branch, Instruction.Create(OpCodes.Ldnull), Instruction.Create(OpCodes.Ret), alternateRead,
            Instruction.Create(OpCodes.Ret) })
            command.Body.Instructions.Add(instruction);
        var snapshot = new MethodReference("Snapshot", module.TypeSystem.Object, widget) { HasThis = false };
        snapshot.Parameters.Add(new ParameterDefinition(widget));

        HskRitualRoleIl.ReplaceUiCache(command, snapshot);

        var instructions = command.Body.Instructions;
        Assert.That(instructions.Take(3).Select(instruction => instruction.OpCode),
            Is.EqualTo(new[] { OpCodes.Ldarg_0, OpCodes.Call, OpCodes.Stloc }));
        Assert.That(instructions[1].Operand, Is.SameAs(snapshot));
        Assert.That(instructions.Count(instruction => instruction.OpCode == OpCodes.Call), Is.EqualTo(1));
        Assert.That(instructions.Any(instruction => instruction.OpCode == OpCodes.Ldsfld), Is.False);
        Assert.That(new[] { previousRead, alternateRead }.Select(instruction => instruction.Operand),
            Is.EqualTo(new[] { command.Body.Variables.Single(), command.Body.Variables.Single() }));
        Assert.That(branch.Operand, Is.SameAs(alternateRead));
    }
}
