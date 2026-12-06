using System.Runtime.CompilerServices;
using HarmonyLib;
using Multiplayer.Client.Patches;

namespace Multiplayer.Tests;

public class HskLandformImportTests
{
    [Test]
    public void PatchedXmlImportCanReadWhileAnotherPeerKeepsTheGraphOpen()
    {
        var harmony = new Harmony("hsk-lab.tests.landform-import");
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "<NodeCanvas/>");
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HskLandformImportTests), nameof(Import)),
                transpiler: new HarmonyMethod(typeof(HskLandformImport), nameof(HskLandformImport.Transpiler)));
            using var peer = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            Assert.That(Import(path), Is.EqualTo("<NodeCanvas/>"));
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            File.Delete(path);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string Import(string path)
    {
        using var stream = new FileStream(path, FileMode.Open);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
