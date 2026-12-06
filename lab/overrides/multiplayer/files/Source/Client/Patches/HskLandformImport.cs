using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskLandformImport
{
    private const string AssemblyName = "TerrainGraph";
    private const string ImportType = "NodeEditorFramework.IO.XMLImportExport";
    private static readonly ConstructorInfo OpenStream = AccessTools.Constructor(typeof(FileStream), new[] { typeof(string), typeof(FileMode) });
    private static readonly MethodInfo OpenImport = AccessTools.DeclaredMethod(typeof(HskLandformImport), nameof(OpenForImport));

    internal static void Install(Harmony harmony)
    {
        var gate = new object();
        bool installed = false;
        void TryPatch(Assembly assembly)
        {
            if (assembly.GetName().Name != AssemblyName || assembly.GetType(ImportType) is not { } type)
                return;
            var import = AccessTools.DeclaredMethod(type, "ImportData", new[] { typeof(object[]) });
            if (import == null)
                return;
            lock (gate)
            {
                if (installed) return;
                harmony.Patch(import, transpiler: new HarmonyMethod(typeof(HskLandformImport), nameof(Transpiler)));
                installed = true;
                AppDomain.CurrentDomain.AssemblyLoad -= OnLoad;
                Log.Message("HSK Landform XML imports use shared read access.");
            }
        }

        void OnLoad(object sender, AssemblyLoadEventArgs args) => TryPatch(args.LoadedAssembly);

        // Lunar can load TerrainGraph after Multiplayer has installed its early patches.
        AppDomain.CurrentDomain.AssemblyLoad += OnLoad;
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            TryPatch(assembly);
    }

    internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var instruction in instructions)
        {
            if (instruction.opcode == OpCodes.Newobj && Equals(instruction.operand, OpenStream))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = OpenImport;
            }
            yield return instruction;
        }
    }

    private static FileStream OpenForImport(string path, FileMode mode) => mode == FileMode.Open
        ? new FileStream(path, mode, FileAccess.Read, FileShare.Read)
        : new FileStream(path, mode);
}
