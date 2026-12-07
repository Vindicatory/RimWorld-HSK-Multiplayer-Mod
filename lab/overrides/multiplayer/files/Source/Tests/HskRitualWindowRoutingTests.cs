using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.Client.Persistent;
using NUnit.Framework;

namespace Tests;

public class HskRitualWindowRoutingTests
{
    private sealed class WindowStack
    {
        public object? SharedDialog;

        public void Add(object window) => throw new InvalidOperationException("Local window rejected the dialog");
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReplayedRitualDispatchesEvenIfTheLocalWindowStackRejectsTheDialog(bool virtualCall)
    {
        var emitter = new DynamicMethod("OpenRitual", typeof(void), new[] { typeof(WindowStack), typeof(object) },
            typeof(HskRitualWindowRoutingTests), skipVisibility: true);
        var il = emitter.GetILGenerator();
        var native = AccessTools.Method(typeof(WindowStack), nameof(WindowStack.Add));
        var route = AccessTools.Method(typeof(HskRitualWindowRoutingTests), nameof(CreateSharedSession));
        var add = new CodeInstruction(virtualCall ? OpCodes.Callvirt : OpCodes.Call, native);
        add.labels.Add(il.DefineLabel());
        var unrelated = new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(object), nameof(GetHashCode)));

        var rewritten = HskRitualWindowRouting.RedirectAdd(new[] { add, unrelated }, native, route).ToArray();
        Assert.That(rewritten[0].labels, Has.Count.EqualTo(1));
        Assert.That(rewritten[1], Is.SameAs(unrelated));

        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(rewritten[0].opcode, (MethodInfo)rewritten[0].operand);
        il.Emit(OpCodes.Ret);
        var open = (Action<WindowStack, object>)emitter.CreateDelegate(typeof(Action<WindowStack, object>));
        var windows = new WindowStack();
        var dialog = new object();
        open(windows, dialog);
        Assert.That(windows.SharedDialog, Is.SameAs(dialog));
    }

    private static void CreateSharedSession(WindowStack windows, object window) => windows.SharedDialog = window;
}
