using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace HskLab;

internal sealed partial class LabCommands
{
    private static readonly string[] Roles = { "Host", "Client", "Solo" };
    private static readonly string[] Expansions = { "Royalty", "Ideology", "Biotech", "Anomaly" };

    private void Prepare(Options options)
    {
        var run = options.RunPath(lab);
        if (Directory.Exists(run) || File.Exists(run))
            throw new InvalidOperationException($"Run already exists at {run}. Pick a new -Run to keep its data.");
        string? saveSource = options.Value("SavesFromRun") != null ? options.RunPath(lab, "SavesFromRun") : null;
        if (saveSource != null && !File.Exists(Path.Combine(saveSource, "manifest.json")))
            throw new InvalidOperationException($"Save source run is not prepared at {saveSource}.");

        var gameRoot = Path.GetFullPath(options.Value("GameRoot") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam", "steamapps", "common", "RimWorld"));
        var version = File.ReadAllText(Path.Combine(gameRoot, "Version.txt")).Trim();
        if (!Regex.IsMatch(version, $"^{Regex.Escape(GameVersion)}(\\s|$)"))
            throw new InvalidOperationException($"Expected RimWorld {GameVersion}. Found {version} at {gameRoot}.");
        if (!File.Exists(Path.Combine(mpRelease, MpAssembly)))
            throw new InvalidOperationException("Multiplayer release is missing. Run Lab.cmd Fetch first.");
        bool hsk = options.Profile == "HSK";
        var build = options.Flag("UseBuiltMultiplayer") || (hsk && HasOverrides) ? StagedMultiplayer() : null;
        var hskRoot = Path.GetFullPath(options.Value("HskRoot") ?? pinnedHsk);
        var template = hsk ? Path.Combine(hskRoot, "ModsConfig.xml") : null;
        if (template != null && !File.Exists(template))
            throw new InvalidOperationException($"HSK profile is missing at {template}. Fetch or pass -HskRoot.");
        var sourceMods = File.Exists(Path.Combine(hskRoot, "Mods", "Harmony", "About", "About.xml"))
            ? Path.Combine(hskRoot, "Mods") : Path.Combine(gameRoot, "Mods");
        var official = new[] { "ludeon.rimworld" }.Concat(Expansions
            .Select(dlc => PackageId(Path.Combine(gameRoot, "Data", dlc))).OfType<string>()).ToArray();
        var original = template != null
            ? ReadHskMods(template)
            : new[] { "zetrith.prepatcher", "brrainz.harmony" }.Concat(official).ToArray();
        var mods = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in Directory.EnumerateDirectories(sourceMods))
        {
            var id = PackageId(folder);
            if (id != null && id != MpId && original.Contains(id) && !mods.TryAdd(id, folder))
                throw new InvalidOperationException($"Duplicate active package ID: {id} in {sourceMods}.");
        }
        var missing = original.Where(id => !official.Contains(id) && !mods.ContainsKey(id)).ToArray();
        if (missing.Length > 0)
            throw new InvalidOperationException($"Profile references missing packages: {string.Join(", ", missing)}.");
        var active = MultiplayerLoadOrder(original, official, out var excluded);

        var game = Path.Combine(run, "game");
        CopyTree(gameRoot, game, "/XD", "Mods", "Source", "/XF", "steam_appid.txt");
        var gameMods = Path.Combine(game, "Mods");
        Directory.CreateDirectory(gameMods);
        foreach (var folder in mods.Values)
            CopyTree(folder, Path.Combine(gameMods, Path.GetFileName(folder)));
        var mp = Path.Combine(gameMods, "Multiplayer");
        CopyTree(mpRelease, mp);
        if (build != null)
            foreach (var folder in new[] { "Assemblies", "AssembliesCustom" })
                CopyTree(Path.Combine(build, folder), Path.Combine(mp, "1.5", folder));
        if (hsk)
            ApplyHskOverlay("Mods", gameMods);

        foreach (var role in hsk ? Roles : Roles[..2])
        {
            var data = Path.Combine(run, role);
            var config = Path.Combine(data, "Config");
            Directory.CreateDirectory(config);
            if (hsk)
            {
                CopyTree(Path.Combine(hskRoot, "Config"), config);
                var characters = Path.Combine(hskRoot, "CharacterEditor");
                if (Directory.Exists(characters))
                    CopyTree(characters, Path.Combine(data, "CharacterEditor"));
                ApplyHskOverlay("Config", config);
            }
            WriteModsConfig(template, role == "Solo" ? original : active, version, Path.Combine(config, "ModsConfig.xml"));
            HskProfileCompatibility.Apply(game, config, role);
            WritePrefs(config, ("devMode", "True"));
            if (role != "Solo")
                WriteLocalServerSettings(config);
            if (saveSource != null)
                foreach (var folder in new[] { "Saves", "MpReplays" })
                {
                    var previous = Path.Combine(saveSource, role, folder);
                    if (Directory.Exists(previous))
                        CopyTree(previous, Path.Combine(data, folder));
                }
        }
        WriteJson(Path.Combine(run, "manifest.json"), new
        {
            profile = options.Profile,
            gameVersionFile = version,
            gameAssemblySha256 = Hash(Path.Combine(game, "RimWorldWin64_Data", "Managed", "Assembly-CSharp.dll")),
            hskCommit = hsk && StringComparer.OrdinalIgnoreCase.Equals(hskRoot, pinnedHsk) ? HskCommit : null,
            hskRoot = hsk ? hskRoot : null,
            multiplayerVersion = MpVersion,
            multiplayerCommit = MpCommit,
            multiplayerBuild = build == null ? "release" : "local",
            multiplayerExcludedMods = excluded,
            multiplayerPatches = build == null ? Array.Empty<Patch>() : patches,
            multiplayerSourceFiles = build == null ? Array.Empty<SourceFile>() : files,
            multiplayerSha256 = Hash(Path.Combine(mp, MpAssembly)),
            modsConfigSha256 = Hash(Path.Combine(run, "Host", "Config", "ModsConfig.xml")),
            activeMods = active,
        });
        Console.WriteLine($"Prepared {options.Profile} ({active.Count} packages): {run}");
    }

    private void ApplyHskOverlay(string folder, string destination)
    {
        var source = Path.Combine(root, "lab", "overrides", "hsk", folder);
        if (Directory.Exists(source))
            CopyTree(source, destination, "/IS", "/IT");
    }

    private void CopyTree(string source, string destination, params string[] options)
    {
        var args = new[] { source, destination, "/E", "/XJ", "/R:1", "/W:1", "/NFL", "/NDL", "/NJH", "/NJS", "/NP" };
        int code = Program.RunProcess("robocopy.exe", root, args.Concat(options).ToArray());
        if (code >= 8)
            throw new IOException($"Could not copy {source} to {destination} (robocopy {code}).");
    }

    private static string? PackageId(string folder)
    {
        var path = Path.Combine(folder, "About", "About.xml");
        return File.Exists(path) ? XDocument.Load(path).Root?.Element("packageId")?.Value.ToLowerInvariant() : null;
    }

    private static string[] ReadHskMods(string template) =>
        XDocument.Load(template).Root!.Element("activeMods")!.Elements("li")
            .Select(item => item.Value.Trim().ToLowerInvariant()).Where(id => id != MpId).ToArray();

    private static List<string> MultiplayerLoadOrder(string[] original, string[] official, out string[] excluded)
    {
        int lastDlc = Array.FindLastIndex(original, official.Contains);
        if (lastDlc < 0)
            throw new InvalidOperationException("The profile must include RimWorld Core.");
        var active = original.ToList();
        active.Insert(lastDlc + 1, MpId);
        // RocketMan's Soyuz plugin changes pawn tick frequency based on the local camera.
        excluded = active.Where(id => id == "krkr.rocketman").ToArray();
        active.RemoveAll(excluded.Contains);
        return active;
    }

    private static void WriteModsConfig(string? template, IEnumerable<string> ids, string version, string destination)
    {
        var config = template != null ? XDocument.Load(template) :
            XDocument.Parse("<ModsConfigData><version/><activeMods/><knownExpansions/></ModsConfigData>");
        config.Root!.SetElementValue("version", version);
        config.Root.Element("activeMods")!.ReplaceAll(ids.Select(id => new XElement("li", id)));
        config.Save(destination);
    }

    internal static void WritePrefs(string config, params (string Name, string Value)[] settings)
    {
        var path = Path.Combine(config, "Prefs.xml");
        var prefs = File.Exists(path) ? XDocument.Load(path, LoadOptions.PreserveWhitespace) : new XDocument(new XElement("PrefsData"));
        foreach (var (name, value) in settings)
            prefs.Root!.SetElementValue(name, value);
        prefs.Save(path);
    }

    private static void WriteLocalServerSettings(string config)
    {
        var server = new XElement("serverSettings", new XElement("directAddress", "127.0.0.1:30502"),
            new XElement("direct", "True"), new XElement("lan", "False"), new XElement("debugMode", "True"));
        var settings = new XElement("ModSettings", new XAttribute("Class", "Multiplayer.Client.MpSettings"), server);
        new XDocument(new XElement("SettingsBlock", settings)).Save(Path.Combine(config, "Mod_Multiplayer_Multiplayer.xml"));
    }

    private void Collect(Options options)
    {
        var run = options.RunPath(lab);
        var manifest = Path.Combine(run, "manifest.json");
        if (!File.Exists(manifest))
            throw new InvalidOperationException($"Run is not prepared at {run}.");
        var report = Path.Combine(run, $"report-{DateTime.Now:yyyyMMdd-HHmmss-fff}");
        Directory.CreateDirectory(report);
        File.Copy(manifest, Path.Combine(report, Path.GetFileName(manifest)));
        foreach (var role in Roles)
        {
            var data = Path.Combine(run, role);
            if (!Directory.Exists(data))
                continue;
            var target = Directory.CreateDirectory(Path.Combine(report, role)).FullName;
            foreach (var relative in new[] { "Player.log", "Player-prev.log", "Quicktest-Hang.log", "Config/ModsConfig.xml" })
            {
                var file = Path.Combine(data, relative);
                if (File.Exists(file))
                    File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
            }
            foreach (var folder in new[] { "MpDesyncs", "MpReplays", "Saves" })
            {
                var location = Path.Combine(data, folder);
                if (!Directory.Exists(location))
                    continue;
                var latest = new DirectoryInfo(location).GetFiles().OrderByDescending(file => file.LastWriteTime).FirstOrDefault();
                if (latest != null)
                    latest.CopyTo(Path.Combine(Directory.CreateDirectory(Path.Combine(target, folder)).FullName, latest.Name));
            }
        }
        Console.WriteLine($"Collected: {report}");
    }
}
