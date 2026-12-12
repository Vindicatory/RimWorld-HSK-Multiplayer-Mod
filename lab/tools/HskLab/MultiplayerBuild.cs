using System.Security.Cryptography;
using System.Text.Json;

namespace HskLab;

internal sealed partial class LabCommands
{
    private static readonly string[] MultiplayerAssemblyFolders = { "Assemblies", "AssembliesCustom" };
    private sealed record WorkspaceInputs(string patchHash, SourceFile[] files);

    private FileStream LockBuildWorkspace()
    {
        Directory.CreateDirectory(lab);
        try
        {
            return File.Open(Path.Combine(lab, "mp-work.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException error)
        {
            throw new InvalidOperationException("Could not lock the Multiplayer build workspace. Wait for the other build, test or deploy command to finish.", error);
        }
    }

    private static T? ReadBuildState<T>(string path) where T : class
    {
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(path)); }
        catch (JsonException) { return null; }
    }

    internal string PrepareBuildWorkspace(bool clean)
    {
        var directory = Path.Combine(lab, "mp-work");
        var inputFile = Path.Combine(directory, "inputs.json");
        var source = Path.Combine(directory, mpFolder);
        var patchHash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { MpCommit, patches })));
        var previous = ReadBuildState<WorkspaceInputs>(inputFile);
        if (Directory.Exists(directory) && (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException($"Build workspace must be a local directory: {directory}");

        if (clean || previous?.patchHash != patchHash || previous.files == null ||
            !File.Exists(Path.Combine(source, "Source", "Client", "Multiplayer.csproj")))
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            CreateStage(workspace: directory);
            WriteJson(inputFile, new WorkspaceInputs(patchHash, files));
            return source;
        }

        var before = previous.files.ToDictionary(file => file.path, StringComparer.OrdinalIgnoreCase);
        var after = files.ToDictionary(file => file.path, StringComparer.OrdinalIgnoreCase);
        var changed = new List<SourceFile>();
        foreach (var file in files)
        {
            var destination = OverlayDestination(source, file.path);
            if (before.TryGetValue(file.path, out var old))
            {
                if (old.sha256 == file.sha256 && File.Exists(destination) && Hash(destination) == file.sha256) continue;
            }
            else if (File.Exists(destination) || Directory.Exists(destination))
            {
                throw new InvalidOperationException($"Overlay already exists upstream or in a patch: {file.path}.");
            }
            changed.Add(file);
        }
        var removed = previous.files.Where(file => !after.ContainsKey(file.path)).ToArray();
        if (changed.Count == 0 && removed.Length == 0) return source;

        File.Delete(inputFile);
        foreach (var file in removed) File.Delete(OverlayDestination(source, file.path));
        foreach (var file in changed) CopyOverlayFile(file, OverlayDestination(source, file.path), overwrite: true);
        WriteJson(inputFile, new WorkspaceInputs(patchHash, files));
        return source;
    }

    private static string OverlayDestination(string source, string path)
    {
        var destination = Path.GetFullPath(Path.Combine(source, path));
        if (!destination.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Overlay path is outside the build workspace: {path}.");
        return destination;
    }

    private void CopyOverlayFile(SourceFile file, string destination, bool overwrite = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(Path.Combine(overlay, file.path), destination, overwrite);
        if (Hash(destination) != file.sha256)
            throw new InvalidOperationException($"Overlay changed while staging {file.path}. Run Build again.");
        if (overwrite) File.SetLastWriteTimeUtc(destination, DateTime.UtcNow);
    }

    private string Build(bool clean)
    {
        using var workLock = LockBuildWorkspace();
        var source = PrepareBuildWorkspace(clean);
        RequireSuccess("dotnet.exe", root, "build", Path.Combine(source, "Source", "Client", "Multiplayer.csproj"),
            "-c", "Release", "--packages", Path.Combine(lab, "nuget"), "--nologo", "-m:1", "-p:NuGetAudit=false");
        HarmonyCompatibility.Validate(Path.Combine(source, "AssembliesCustom", "Multiplayer.dll"),
            Path.Combine(pinnedHsk, "Mods", "Harmony", "Current", "Assemblies", "0Harmony.dll"));
        if (new LabCommands(root).overrideHash != overrideHash)
            throw new InvalidOperationException("Multiplayer overrides changed during the build. Run Build again.");

        if (CurrentBuildSource() is { } current && Directory.Exists(current) && SameBuildOutputs(source, current))
        {
            Console.WriteLine($"Multiplayer build is current: {current}");
            return current;
        }

        var id = Guid.NewGuid().ToString("N");
        var directory = Path.Combine(lab, "builds", id);
        var published = Path.Combine(directory, mpFolder);
        Directory.CreateDirectory(published);
        foreach (var folder in MultiplayerAssemblyFolders)
            CopyTree(Path.Combine(source, folder), Path.Combine(published, folder));
        File.Copy(Path.Combine(source, "LICENSE"), Path.Combine(published, "LICENSE"));
        var marker = Path.Combine(directory, "build.json");
        WriteJson(marker, new BuildInfo(id, MpCommit, overrideHash));
        File.Move(marker, buildInfo, overwrite: true);
        Console.WriteLine($"Published Multiplayer build: {published}");
        return published;
    }

    private static bool SameBuildOutputs(string source, string published)
    {
        foreach (var folder in MultiplayerAssemblyFolders)
        {
            var oldFolder = Path.Combine(published, folder);
            var newFolder = Path.Combine(source, folder);
            if (!Directory.Exists(oldFolder)) return false;
            var names = Directory.GetFiles(newFolder).Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal).ToArray();
            if (!names.SequenceEqual(Directory.GetFiles(oldFolder).Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal)) ||
                names.Any(name => Hash(Path.Combine(oldFolder, name!)) != Hash(Path.Combine(newFolder, name!)))) return false;
        }
        return true;
    }
}
