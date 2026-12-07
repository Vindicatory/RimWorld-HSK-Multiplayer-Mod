using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.Client.Patches;
using NUnit.Framework;

namespace Multiplayer.Tests;

public class HskAlienPawnCopyTests
{
    private sealed class PawnAppearance
    {
        public readonly List<int>? addonVariants;
        public readonly List<string>? addonColors;
        public readonly List<int>? otherVisualData;

        public PawnAppearance(List<int>? variants, List<string>? colors, List<int>? other)
        {
            addonVariants = variants;
            addonColors = colors;
            otherVisualData = other;
        }

        public void CopyAlienData() { }
    }

    [TestCase(nameof(PawnAppearance.addonVariants), typeof(int))]
    [TestCase(nameof(PawnAppearance.addonColors), typeof(string))]
    public void CopyAcceptsUninitializedAddOnData(string name, Type elementType)
    {
        var owner = typeof(PawnAppearance);
        var field = owner.GetField(name)!;
        var load = new CodeInstruction(OpCodes.Ldfld, field);
        var unrelated = new CodeInstruction(OpCodes.Ldfld, owner.GetField(nameof(PawnAppearance.otherVisualData)));
        var code = HskAlienPawnCopy.Transpiler(new[] { load, unrelated }, owner.GetMethod(nameof(PawnAppearance.CopyAlienData))!).ToArray();

        Assert.That(code, Has.Length.EqualTo(3));
        Assert.That(code[0], Is.SameAs(load));
        Assert.That(code[2], Is.SameAs(unrelated));
        Assert.That(code[1].opcode, Is.EqualTo(OpCodes.Call));
        var guard = (MethodInfo)code[1].operand;
        Assert.That(guard.GetGenericArguments(), Is.EqualTo(new[] { elementType }));
        Assert.That(guard.Invoke(null, new object?[] { null }), Is.Empty);
        var existing = Activator.CreateInstance(field.FieldType);
        Assert.That(guard.Invoke(null, new[] { existing }), Is.SameAs(existing));
    }
}
