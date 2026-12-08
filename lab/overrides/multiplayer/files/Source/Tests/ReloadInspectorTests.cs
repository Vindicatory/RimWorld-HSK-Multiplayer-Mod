using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.Client.Saving;

namespace Multiplayer.Tests;

public class ReloadInspectorTests
{
    private sealed class Song { public int clip; }
    private static bool HasMenuPlayer(bool available) => available;

    [TestCase(true, 3)]
    [TestCase(false, 2)]
    public void ThemeStillSetsTheClipWhenItsMenuPlayerIsAbsent(bool player, int expected)
    {
        var method = new DynamicMethod("entrySong", typeof(void), new[] { typeof(Song), typeof(bool) }, typeof(Song), true);
        var il = method.GetILGenerator();
        var clip = AccessTools.Field(typeof(Song), nameof(Song.clip));
        var end = il.BeginExceptionBlock();
        var code = new List<CodeInstruction> {
            new(OpCodes.Ldarg_0), new(OpCodes.Ldc_I4_2), new(OpCodes.Stfld, clip),
            new(OpCodes.Ldtoken, typeof(Song)), new(OpCodes.Pop),
            new(OpCodes.Ldarg_0), new(OpCodes.Ldc_I4_3), new(OpCodes.Stfld, clip), new(OpCodes.Leave, end)
        };
        // Bind the runtime state probe to the second argument in this stand-in.
        Assert.That(ReloadInspector.GuardEntrySongPlayer(code, clip, typeof(Song),
            AccessTools.Method(typeof(ReloadInspectorTests), nameof(HasMenuPlayer)), il), Is.True);
        foreach (var op in code)
        {
            foreach (var label in op.labels) il.MarkLabel(label);
            switch (op.operand)
            {
                case System.Reflection.MethodInfo called: il.Emit(OpCodes.Ldarg_1); il.Emit(op.opcode, called); break;
                case System.Reflection.FieldInfo field: il.Emit(op.opcode, field); break;
                case Type type: il.Emit(op.opcode, type); break;
                case Label label: il.Emit(op.opcode, label); break;
                default: il.Emit(op.opcode); break;
            }
        }
        il.BeginFinallyBlock();
        il.EndExceptionBlock();
        il.Emit(OpCodes.Ret);
        var song = new Song();
        ((Action<Song, bool>)method.CreateDelegate(typeof(Action<Song, bool>)))(song, player);
        Assert.That(song.clip, Is.EqualTo(expected));
    }

    [Test]
    public void ChoosesTheSameEligibleBioSubjectFromEitherPawnOrder()
    {
        var colonists = new[] { (Id: 8, HasBio: true), (Id: 2, HasBio: false), (Id: 4, HasBio: true) };
        Assert.That(ReloadInspector.ProbeSubject(colonists, pawn => pawn.HasBio, pawn => pawn.Id).Id, Is.EqualTo(4));
        Assert.That(ReloadInspector.ProbeSubject(colonists.Reverse(), pawn => pawn.HasBio, pawn => pawn.Id).Id, Is.EqualTo(4));
    }

    [TestCase(true, false, false, true)]
    [TestCase(true, true, true, true)]
    [TestCase(true, true, false, false)]
    [TestCase(false, false, true, false)]
    public void RequestsTheThemeAfterMenuBypassOrAssetReset(bool initialized, bool saved, bool changed, bool expected) =>
        Assert.That(ReloadInspector.NeedsThemeApplication(initialized, saved, changed), Is.EqualTo(expected));

    [Test]
    public void ReopensTheNewVisibleTabWithItsOpenCallback()
    {
        var hidden = new Tab(false);
        var current = new Tab(true);
        var reopened = new List<Tab>();

        Assert.That(ReloadInspector.Reopen(new[] { hidden, current }, typeof(Tab), tab => tab.Visible, reopened.Add), Is.True);
        Assert.That(reopened, Is.EqualTo(new[] { current }));
        Assert.That(ReloadInspector.Reopen(new[] { hidden }, typeof(Tab), tab => tab.Visible, reopened.Add), Is.False);
        Assert.That(reopened, Has.Count.EqualTo(1));
    }

    private sealed record Tab(bool Visible);

    [TestCase(true)]
    [TestCase(false)]
    public void RestoreSelectsResolvedItemsInOrderBeforeCheckingTab(bool tabVisible)
    {
        var selected = new List<int>();
        var tab = ReloadInspector.Restore(new[] { 7, -1, 3 }, id => id > 0, selected.Add, typeof(string), type =>
        {
            Assert.That(selected, Is.EqualTo(new[] { 7, 3 }));
            return tabVisible && type == typeof(string);
        });
        Assert.That(selected, Is.EqualTo(new[] { 7, 3 }));
        Assert.That(tab, Is.EqualTo(tabVisible ? typeof(string) : null));
    }

    [Test]
    public void MissingSelectionDoesNotQueryPawnTabs()
    {
        Assert.That(ReloadInspector.Restore(Array.Empty<int>(), _ => true, _ => Assert.Fail(),
            typeof(string), _ => throw new InvalidOperationException()), Is.Null);
    }

    [Test]
    public void ArchiveIncludesEarlierStanceChangesOnlyForTheDivergingPawn()
    {
        var buffer = new Client.Desyncs.HskJobTraceBuffer();
        buffer.Add(90, 7, "90 setStance warmup");
        buffer.Add(91, 8, "91 setStance other");
        buffer.Add(100, 7, "100 tick");
        var report = buffer.Format(100, 7);
        Assert.That(report, Does.Contain("warmup").And.Contain("100 tick").And.Not.Contain("other"));
    }

    [TestCase(true, true, true, false)]
    [TestCase(true, true, false, true)]
    [TestCase(true, false, false, false)]
    [TestCase(false, true, false, true)]
    public void ReloadReusesOnlyAnExistingCameraLoader(bool reload, bool camera, bool loader, bool expected) =>
        Assert.That(ReloadInspector.NeedsThemeLoader(reload, camera, loader), Is.EqualTo(expected));
}
