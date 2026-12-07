using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace HskLab;

internal sealed partial class LabCommands
{
    private const string HskCommit = "501201033c53e758396c10df6e4ec354de327aa5";
    internal const string MpCommit = "27c0912007e3ce545174cf972919922a671d2191";
    private const string MpVersion = "0.10.7";
    private const string GameVersion = "1.5.4409";
    private const string MpId = "rwmt.multiplayer";
    private const string MpAssembly = "1.5/AssembliesCustom/Multiplayer.dll";
    internal const string SourceArchive = "Multiplayer-27c0912-source.zip";
    private readonly string root;
    private readonly string lab;
    private readonly string patchDir;
    private readonly string overlay;
    private readonly string buildInfo;
    private readonly string mpRelease;
    private readonly string pinnedHsk;
    private readonly string mpFolder = $"Multiplayer-{MpCommit}";
    private readonly Patch[] patches;
    private readonly SourceFile[] files;
    private readonly string overrideHash;
    private bool HasOverrides => patches.Length != 0 || files.Length != 0;

    private sealed record Patch(string name, string sha256);
    private sealed record SourceFile(string path, string sha256);
    private sealed record BuildInfo(string id, string commit, string overrideHash);
    private sealed record Stage(string Id, string Directory, string Source);

    internal LabCommands(string root)
    {
        this.root = root;
        lab = Path.Combine(root, ".lab");
        patchDir = Path.Combine(root, "lab", "overrides", "multiplayer");
        overlay = Path.Combine(patchDir, "files");
        buildInfo = Path.Combine(lab, "mp-build.json");
        mpRelease = Path.Combine(lab, "mp-release", "Multiplayer");
        pinnedHsk = Path.Combine(lab, "hsk-source", $"Hardcore-SK-{HskCommit}");
        patches = Directory.Exists(patchDir) ? Directory.GetFiles(patchDir, "*.patch")
            .OrderBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase)
            .Select(path => new Patch(Path.GetFileName(path), Hash(path))).ToArray() : Array.Empty<Patch>();
        files = Directory.Exists(overlay) ? Directory.GetFiles(overlay, "*", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.CurrentCultureIgnoreCase)
            .Select(path => new SourceFile(Path.GetRelativePath(overlay, path).Replace('\\', '/'), Hash(path))).ToArray()
            : Array.Empty<SourceFile>();
        var payload = JsonSerializer.Serialize(new { patches, files }, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        overrideHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
    }

    internal int Execute(string action, string[] arguments)
    {
        var options = new Options(arguments);
        switch (action.ToLowerInvariant())
        {
            case "fetch": Fetch(); break;
            case "review": Review(); break;
            case "edit":
                var edit = CreateStage(edit: true);
                Console.WriteLine($"Edit ID: {edit.Id}\nMultiplayer source: {edit.Source}");
                break;
            case "exportpatch": ExportPatch(options); break;
            case "build": Build(options.Flag("Clean")); break;
            case "release": Release(options); break;
            case "publishrelease": PublishRelease(options); break;
            case "test": return Test();
            case "prepare": Prepare(options); break;
            case "deploy": Deploy(options); break;
            case "start": return Quicktest.Launch(options.RunPath(lab), options.Role, options.Flag("Connect"));
            case "collect": Collect(options); break;
            default: throw new ArgumentException($"Unknown lab action: {action}.");
        }
        return 0;
    }

    internal int Test(Func<string[], int>? run = null, bool requireLocalBuild = false)
    {
        using var workLock = LockBuildWorkspace();
        string source = Path.Combine(lab, "mp-source", mpFolder);
        if (HasOverrides || requireLocalBuild)
        {
            var published = StagedMultiplayer();
            source = File.Exists(Path.Combine(published, "Source", "Tests", "Tests.csproj"))
                ? published : PrepareBuildWorkspace(clean: false);
        }
        string[] args = { "test", Path.Combine(source, "Source", "Tests", "Tests.csproj"), "-c", "Release", "-m:1", "--nologo",
            $"-p:RestorePackagesPath={Path.Combine(lab, "nuget")}", "-p:NuGetAudit=false" };
        return run == null ? Program.RunProcess("dotnet.exe", root, args) : run(args);
    }

    internal string StagedMultiplayer()
    {
        if (!File.Exists(buildInfo))
            throw new InvalidOperationException("Multiplayer has no local build. Run Lab.cmd Build first.");
        if (CurrentBuildSource() is not { } source)
            throw new InvalidOperationException("Multiplayer revision or overrides changed. Run Lab.cmd Build again.");
        if (!File.Exists(Path.Combine(source, "AssembliesCustom", "Multiplayer.dll")))
            throw new InvalidOperationException($"Local Multiplayer build is incomplete at {source}.");
        return source;
    }

    private void Fetch()
    {
        FetchArchive($"Multiplayer-v{MpVersion}.zip",
            $"https://github.com/rwmt/Multiplayer/releases/download/v{MpVersion}/Multiplayer-v{MpVersion}.zip",
            Path.Combine(lab, "mp-release"), Path.Combine(mpRelease, "About", "About.xml"),
            "69F107250E2D3C40940667F851A35A825337CB4A8260996B4B86ABB993E14CF6");
        FetchArchive(SourceArchive, $"https://codeload.github.com/rwmt/Multiplayer/zip/{MpCommit}",
            Path.Combine(lab, "mp-source"), Path.Combine(lab, "mp-source", mpFolder, "Source", "Client", "Multiplayer.csproj"),
            "A4574A29118288FDE59D3988D3BF7BB6302D5D2149CDC26902969DFF901F8987");
        FetchArchive("Hardcore-SK-5012010.zip", $"https://codeload.github.com/HardcoreSK/Hardcore-SK/zip/{HskCommit}",
            Path.Combine(lab, "hsk-source"), Path.Combine(pinnedHsk, "ModsConfig.xml"));
    }

    private void FetchArchive(string name, string url, string destination, string content, string? expectedHash = null)
    {
        var marker = Path.Combine(destination, ".complete");
        if (File.Exists(marker) && File.Exists(content))
            return;
        Directory.CreateDirectory(Path.Combine(lab, "downloads"));
        Directory.CreateDirectory(destination);
        var archive = Path.Combine(lab, "downloads", name);
        if (!File.Exists(archive) || new FileInfo(archive).Length == 0)
        {
            RequireSuccess("curl.exe", root, "--fail", "--location", "--silent", "--show-error", "--retry", "2",
                "--output", archive + ".partial", url);
            File.Move(archive + ".partial", archive, overwrite: true);
        }
        if (expectedHash != null && Hash(archive) != expectedHash)
            throw new InvalidOperationException($"Unexpected SHA-256 for {archive}.");
        ZipFile.ExtractToDirectory(archive, destination, overwriteFiles: true);
        if (!File.Exists(content))
            throw new InvalidOperationException($"Extraction did not produce {content}.");
        File.WriteAllText(marker, "");
    }

    private string? CurrentBuildSource()
    {
        var build = ReadBuildState<BuildInfo>(buildInfo);
        return build != null && build.commit == MpCommit && build.overrideHash == overrideHash &&
            Regex.IsMatch(build.id, "^[a-fA-F0-9]{32}$") ? Path.Combine(lab, "builds", build.id, mpFolder) : null;
    }

    private Stage CreateStage(bool review = false, bool edit = false, string? workspace = null)
    {
        var archive = Path.Combine(lab, "downloads", SourceArchive);
        if (!File.Exists(archive))
            throw new InvalidOperationException("Multiplayer source archive is missing. Run Lab.cmd Fetch first.");
        var id = Guid.NewGuid().ToString("N");
        var directory = workspace ?? Path.Combine(lab, "builds", id);
        var source = Path.Combine(directory, mpFolder);
        Directory.CreateDirectory(directory);
        ZipFile.ExtractToDirectory(archive, directory);
        if (patches.Length != 0 || review || edit)
        {
            Git(source, "init", "--quiet");
            Git(source, "config", "--local", "core.longpaths", "true");
            if (review || edit)
            {
                Git(source, "config", "--local", "core.autocrlf", "false");
                Git(source, "config", "--local", "core.eol", "lf");
            }
            if (review)
                Git(source, "-c", "core.safecrlf=false", "add", "--all");
            foreach (var patch in patches)
                Git(source, "apply", "--", Path.Combine(patchDir, patch.name));
        }
        foreach (var file in files)
        {
            var destination = Path.Combine(source, file.path);
            if (File.Exists(destination) || Directory.Exists(destination))
                throw new InvalidOperationException($"Overlay already exists upstream or in a patch: {file.path}.");
            CopyOverlayFile(file, destination);
        }
        if (edit)
        {
            Git(source, "-c", "core.safecrlf=false", "add", "--all");
            File.WriteAllText(Path.Combine(directory, "edit.txt"), $"{MpCommit}/{overrideHash}");
        }
        return new Stage(id, directory, source);
    }

    private void Review()
    {
        if (!HasOverrides)
        {
            Console.WriteLine("No Multiplayer overrides to review.");
            return;
        }
        var stage = CreateStage(review: true);
        Git(stage.Source, "-c", "core.safecrlf=false", "add", "--intent-to-add", "--all");
        Git(stage.Source, "diff", "--check");
        Console.WriteLine($"Multiplayer changes against {MpCommit}");
        Git(stage.Source, "--no-pager", "diff", "--color=auto");
        Console.WriteLine($"Multiplayer source: {stage.Source}");
    }

    private void ExportPatch(Options options)
    {
        var id = options.Value("EditId");
        var name = options.Value("PatchName");
        if (id == null || !Regex.IsMatch(id, "^[a-fA-F0-9]{32}$") || name == null ||
            !Regex.IsMatch(name, "^[0-9]{4}-[a-z0-9]+(?:-[a-z0-9]+)*\\.patch$"))
            throw new ArgumentException("Pass -EditId from Edit and a -PatchName such as 0004-my-fix.patch.");
        if (patches.Length > 0 && StringComparer.Ordinal.Compare(name, patches[^1].name) <= 0)
            throw new ArgumentException("Use a patch name that sorts after the existing patches.");
        var directory = Path.Combine(lab, "builds", id);
        var marker = Path.Combine(directory, "edit.txt");
        if (!File.Exists(marker) || File.ReadAllText(marker).Trim() != $"{MpCommit}/{overrideHash}")
            throw new InvalidOperationException("The Edit ID is invalid or the overrides changed. Run Edit again.");
        var source = Path.Combine(directory, mpFolder);
        if (files.Length != 0 && Program.RunProcess("git.exe", source,
                new[] { "--literal-pathspecs", "diff", "--quiet", "--" }.Concat(files.Select(file => file.path)).ToArray()) != 0)
            throw new InvalidOperationException("Edit overlay files under overrides/multiplayer/files directly.");
        Git(source, "diff", "--check");
        var generated = Path.Combine(directory, "export.patch");
        Git(source, "diff", "--no-ext-diff", "--no-textconv", "--no-renames", "--no-color", "--binary",
            "--src-prefix=a/", "--dst-prefix=b/", $"--output={generated}", "--");
        if (new FileInfo(generated).Length == 0)
            throw new InvalidOperationException("No changes to tracked files to export.");
        Directory.CreateDirectory(patchDir);
        var destination = Path.Combine(patchDir, name);
        File.Move(generated, destination);
        Console.WriteLine($"Generated patch: {destination}");
    }

    private static void Git(string path, params string[] args) => RequireSuccess("git.exe", path, args);

    private static void RequireSuccess(string file, string directory, params string[] arguments)
    {
        int code = Program.RunProcess(file, directory, arguments);
        if (code != 0)
            throw new InvalidOperationException($"{file} {arguments[0]} failed with exit code {code} in {directory}.");
    }

    private static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        using var hash = SHA256.Create();
        return Convert.ToHexString(hash.ComputeHash(stream));
    }

    private static void WriteJson(string path, object data) =>
        File.WriteAllText(path, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));

    internal sealed class Options
    {
        private readonly Dictionary<string, string?> values = new(StringComparer.OrdinalIgnoreCase);

        internal Options(string[] args)
        {
            for (int index = 0; index < args.Length; index++)
            {
                var arg = args[index];
                if (arg.Length < 2 || arg[0] != '-')
                    throw new ArgumentException($"Unexpected argument: {arg}.");
                var key = arg.TrimStart('-');
                if (key.Equals("Connect", StringComparison.OrdinalIgnoreCase) ||
                    key.Equals("UseBuiltMultiplayer", StringComparison.OrdinalIgnoreCase) ||
                    key.Equals("Clean", StringComparison.OrdinalIgnoreCase) ||
                    key.Equals("Dry-Run", StringComparison.OrdinalIgnoreCase))
                    values.Add(key, null);
                else if (index + 1 < args.Length && new[] { "Profile", "Run", "Role", "GameRoot", "HskRoot",
                             "SavesFromRun", "EditId", "PatchName", "Version" }.Contains(key, StringComparer.OrdinalIgnoreCase))
                    values.Add(key, args[++index]);
                else
                    throw new ArgumentException($"Unknown or incomplete option: {arg}.");
            }
        }

        internal string? Value(string key) => values.GetValueOrDefault(key);
        internal bool Flag(string key) => values.ContainsKey(key);
        internal string Profile => Name("Profile", "HSK", "Control");
        internal string Role => Name("Role", "Host", "Client", "Solo");
        internal string RunPath(string lab, string key = "Run")
        {
            var name = Value(key) ?? "first";
            if (!Regex.IsMatch(name, "^[a-zA-Z0-9][a-zA-Z0-9_-]{0,31}$"))
                throw new ArgumentException($"Invalid {key}: {name}.");
            return Path.Combine(lab, "r", $"{Profile}-{name}");
        }

        private string Name(string key, params string[] choices)
        {
            var value = Value(key) ?? choices[0];
            return choices.FirstOrDefault(choice => choice.Equals(value, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"Invalid {key}: {value}.");
        }
    }
}
