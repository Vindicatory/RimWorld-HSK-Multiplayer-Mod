using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace HskLab;

internal sealed partial class LabCommands
{
    private const string ReleaseGameVersion = GameVersion + " rev1118";
    private const string ReleaseGameSeries = "1.5";
    private const string ReleaseRepository = "Vindicatory/RimWorld-HSK-Multiplayer-Mod";

    private static string ReleaseVersion(Options options)
    {
        string version = options.Value("Version") ?? "";
        if (version.StartsWith('v'))
            version = version[1..];
        if (version.Length > 48 || !Regex.IsMatch(version, @"\A[0-9]+\.[0-9]+\.[0-9]+(?:-[A-Za-z0-9]+(?:[.-][A-Za-z0-9]+)*)?\z"))
            throw new ArgumentException("Use -Version with a version such as 0.1.0-alpha.1.");
        return version;
    }

    private string ReleaseArchive(string version) =>
        Path.Combine(lab, "releases", $"HSK-Multiplayer-v{version}.zip");

    private void Release(Options options)
    {
        string version = ReleaseVersion(options);
        string destination = ReleaseArchive(version);
        if (File.Exists(destination))
            throw new IOException($"Release already exists at {destination}. Choose a new version.");

        Fetch();
        string build = Build(clean: true);
        string scratch = Path.Combine(lab, "tmp", $"release-{Guid.NewGuid():N}");
        string staging = Path.Combine(scratch, "package");
        string archive = Path.Combine(scratch, "release.zip");
        Directory.CreateDirectory(staging);
        try
        {
            PopulateRelease(staging, build, version);
            ZipFile.CreateFromDirectory(staging, archive, CompressionLevel.Optimal, includeBaseDirectory: false);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Move(archive, destination);
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }

        Console.WriteLine($"Release ZIP: {destination}");
        Console.WriteLine($"SHA-256: {Hash(destination)}");
    }

    private void PopulateRelease(string staging, string build, string version)
    {
        string mod = Path.Combine(staging, "Mods", "Multiplayer");
        string about = Path.Combine(mod, "About");
        Directory.CreateDirectory(about);
        WriteReleaseAbout(Path.Combine(about, "About.xml"), version);
        foreach (string file in new[] { "ModIcon.png", "Preview.png" })
            File.Copy(Path.Combine(mpRelease, "About", file), Path.Combine(about, file));
        var loadFolders = XDocument.Load(Path.Combine(mpRelease, "LoadFolders.xml"));
        loadFolders.Root!.Elements().Where(element => element.Name != "v" + ReleaseGameSeries).Remove();
        loadFolders.Save(Path.Combine(mod, "LoadFolders.xml"));

        CopyTree(Path.Combine(mpRelease, "Textures"), Path.Combine(mod, "Textures"));
        foreach (string folder in new[] { "Defs", "Languages" })
            CopyTree(Path.Combine(mpRelease, ReleaseGameSeries, folder), Path.Combine(mod, ReleaseGameSeries, folder));
        foreach (string folder in MultiplayerAssemblyFolders)
            CopyTree(Path.Combine(build, folder), Path.Combine(mod, ReleaseGameSeries, folder));

        string modOverlay = Path.Combine(root, "lab", "overrides", "hsk", "Mods", "Multiplayer");
        if (Directory.Exists(modOverlay))
            CopyTree(modOverlay, mod, "/IS", "/IT");

        string template = Path.Combine(pinnedHsk, "ModsConfig.xml");
        string[] official = new[] { "ludeon.rimworld" }
            .Concat(Expansions.Select(expansion => "ludeon.rimworld." + expansion.ToLowerInvariant())).ToArray();
        var active = MultiplayerLoadOrder(ReadHskMods(template), official, out var excluded);
        string config = Path.Combine(staging, "Config");
        Directory.CreateDirectory(config);
        WriteModsConfig(template, active, ReleaseGameVersion, Path.Combine(config, "ModsConfig.xml"));
        foreach (string settings in new[] { HskProfileCompatibility.FishSettingsFile, PerformanceOptimizerCompatibility.SettingsFile })
        {
            string defaults = Path.Combine(pinnedHsk, "Config", settings);
            if (File.Exists(defaults))
                File.Copy(defaults, Path.Combine(config, settings));
        }
        HskProfileCompatibility.Apply(pinnedHsk, config, "Host");

        string assets = Path.Combine(root, "lab", "release");
        string compiler = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "Microsoft.NET", "Framework", "v4.0.30319", "csc.exe");
        string updater = Path.Combine(assets, "Updater.cs");
        RequireSuccess(compiler, root, "/nologo", "/optimize+", "/target:exe",
            "/reference:System.IO.Compression.dll,System.IO.Compression.FileSystem.dll,System.Web.Extensions.dll",
            "/out:" + Path.Combine(staging, "Update-HSK.exe"), updater);
        File.Copy(updater, Path.Combine(staging, "Updater.cs"));
        File.Copy(Path.Combine(assets, "INSTALL.md"), Path.Combine(staging, "INSTALL.md"));
        string licenses = Path.Combine(mod, "Licenses");
        CopyTree(Path.Combine(assets, "Licenses"), licenses);
        File.Copy(Path.Combine(build, "LICENSE"), Path.Combine(licenses, "Multiplayer-MIT.txt"));
        string compressionPackage = Path.Combine(lab, "nuget", "system.io.compression", "4.3.0");
        File.Copy(Path.Combine(compressionPackage, "dotnet_library_license.txt"), Path.Combine(licenses, "System.IO.Compression-License.txt"));
        File.Copy(Path.Combine(compressionPackage, "ThirdPartyNotices.txt"), Path.Combine(licenses, "System.IO.Compression-Notices.txt"));

        WriteJson(Path.Combine(staging, "release-manifest.json"), new
        {
            version,
            rimworld = ReleaseGameVersion,
            hskCommit = HskCommit,
            multiplayerUpstreamVersion = MpVersion,
            multiplayerUpstreamCommit = MpCommit,
            multiplayerSourceHash = overrideHash,
            multiplayerSha256 = Hash(Path.Combine(mod, MpAssembly)),
            modsConfigSha256 = Hash(Path.Combine(config, "ModsConfig.xml")),
            activeMods = active,
            excludedMods = excluded,
        });
    }

    private void WriteReleaseAbout(string path, string version)
    {
        var about = XDocument.Load(Path.Combine(mpRelease, "About", "About.xml"));
        var metadata = about.Root!;
        metadata.SetElementValue("name", "HSK Multiplayer");
        metadata.SetElementValue("modVersion", version);
        metadata.SetElementValue("url", $"https://github.com/{ReleaseRepository}");
        metadata.SetElementValue("description",
            $"HSK Multiplayer {version} for RimWorld {GameVersion}. Based on RimWorld Multiplayer {MpVersion}. " +
            "Load after Core and the official expansions. See INSTALL.md in the release archive.");
        metadata.Element("supportedVersions")!.ReplaceAll(new XElement("li", ReleaseGameSeries));
        metadata.Element("loadAfter")!.Add(new XElement("li", "Ludeon.RimWorld.Anomaly"));
        about.Save(path);
    }
}
