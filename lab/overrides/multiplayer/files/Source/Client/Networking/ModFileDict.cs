using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Multiplayer.Common;

namespace Multiplayer.Client;

public class ModFileDict : IEnumerable<KeyValuePair<string, Dictionary<string, ModFile>>>
{
    private readonly Dictionary<string, Dictionary<string, ModFile>> files = new();

    public void Add(string mod, ModFile file) => files.GetOrAddNew(mod)[file.relPath] = file;

    public ModFile? GetOrDefault(string mod, string relPath)
    {
        if (files.TryGetValue(mod, out var modFiles) && modFiles.TryGetValue(relPath, out var file))
            return file;
        return null;
    }

    public bool DictsEqual(ModFileDict other) =>
        files.Count == other.files.Count &&
        files.All(mod => other.files.TryGetValue(mod.Key, out var otherFiles) &&
            mod.Value.Count == otherFiles.Count &&
            mod.Value.All(file => otherFiles.TryGetValue(file.Key, out var otherFile) &&
                file.Value.hash == otherFile.hash));

    internal bool MatchesForMods(ModFileDict other, IReadOnlyList<string> modIds) =>
        CopyWithMods(modIds).DictsEqual(other.CopyWithMods(modIds));

    public ModFileDict CopyWithMods(IEnumerable<string> modIds)
    {
        var dict = new ModFileDict();
        foreach (var modId in modIds)
            if (files.TryGetValue(modId, out var modFiles))
                dict.files[modId] = modFiles;
        return dict;
    }

    public IEnumerator<KeyValuePair<string, Dictionary<string, ModFile>>> GetEnumerator() => files.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

public struct ModFile
{
    public string absPath;
    public string relPath;
    public int hash;

    public ModFile(string absPath, string relPath, int hash)
    {
        this.absPath = absPath?.Replace('\\', '/');
        this.relPath = RelativePath(relPath);
        this.hash = hash;
    }

    internal static string RelativePath(string path) => path.Replace('\\', '/').TrimStart('/');

    public bool Equals(ModFile other) => relPath == other.relPath && hash == other.hash;

    public override bool Equals(object obj) => obj is ModFile other && Equals(other);

    public override int GetHashCode() => unchecked((relPath?.GetHashCode() ?? 0) * 397 ^ hash);
}
