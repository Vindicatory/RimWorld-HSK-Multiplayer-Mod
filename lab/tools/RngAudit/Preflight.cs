using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using Multiplayer.Client.Patches;

namespace HskLab.RngAudit;

public static partial class ProfileAudit
{
    private sealed record Check(bool Error, string Name, string Evidence);

    public static bool WritePreflight(string run, TextWriter log)
    {
        run = Path.GetFullPath(run);
        var results = new List<Check>();
        void Error(string name, string evidence) => results.Add(new(true, name, evidence));
        void Review(string name, string evidence) => results.Add(new(false, name, evidence));

        string game = Path.Combine(run, "game");
        string managed = Path.Combine(game, "RimWorldWin64_Data", "Managed");
        var host = ReadMods(Path.Combine(run, "Host", "Config", "ModsConfig.xml"));
        var client = ReadMods(Path.Combine(run, "Client", "Config", "ModsConfig.xml"));
        if (host.Version != client.Version || !host.Ids.SequenceEqual(client.Ids, StringComparer.OrdinalIgnoreCase))
            Error("Profile parity", "Host and client must have the same game version and ordered active packages.");
        foreach (var (role, ids) in new[] { ("Host", host.Ids), ("Client", client.Ids) })
            foreach (var duplicate in ids.GroupBy(id => id, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
                Error("Duplicate active package", $"{role}: {duplicate.Key}");

        var active = host.Ids.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var installed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var dlls = new List<string>();
        foreach (var root in new[] { Path.Combine(game, "Mods"), Path.Combine(game, "Data") }.Where(Directory.Exists))
            foreach (var mod in Directory.EnumerateDirectories(root))
            {
                string about = Path.Combine(mod, "About", "About.xml");
                if (!File.Exists(about))
                    continue;
                var id = XDocument.Load(about).Root?.Element("packageId")?.Value.Trim();
                if (id == null || !active.Contains(id))
                    continue;
                if (!installed.TryAdd(id, mod))
                    Error("Duplicate installed package", $"{id}: {installed[id]} and {mod}");
                dlls.AddRange(ModAssemblies(mod, id, new Version(host.Version.Major, host.Version.Minor), active));
            }
        foreach (var id in active.Where(id => !installed.ContainsKey(id)))
            Error("Missing active package", id);

        string gameAssembly = Path.Combine(managed, "Assembly-CSharp.dll");
        string mp = dlls.FirstOrDefault(path => Path.GetFileName(path).Equals("Multiplayer.dll", StringComparison.OrdinalIgnoreCase)) ?? "";
        var manifestPath = Path.Combine(run, "manifest.json");
        if (!File.Exists(manifestPath))
            Error("Prepared manifest", "manifest.json is missing.");
        else
        {
            using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
            CheckHash("gameAssemblySha256", gameAssembly);
            if (active.Contains("rwmt.multiplayer"))
                CheckHash("multiplayerSha256", mp);

            void CheckHash(string key, string path)
            {
                if (!File.Exists(path) || !manifest.RootElement.TryGetProperty(key, out var expected))
                {
                    Error("Prepared manifest", $"Missing binary or checksum for {key}.");
                    return;
                }
                using var stream = File.OpenRead(path);
                using var sha = SHA256.Create();
                if (!string.Equals(expected.GetString(), Convert.ToHexString(sha.ComputeHash(stream)), StringComparison.OrdinalIgnoreCase))
                    Error("Prepared manifest", $"Checksum differs for {Path.GetFileName(path)}.");
            }
        }

        var index = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var references = new List<(string Assembly, string Dependency)>();
        foreach (var path in dlls.Concat(Directory.Exists(managed) ? Directory.EnumerateFiles(managed, "*.dll") : Enumerable.Empty<string>()))
        {
            using var stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            if (!pe.HasMetadata)
                continue;
            var md = pe.GetMetadataReader();
            if (!md.IsAssembly)
                continue;
            string name = md.GetString(md.GetAssemblyDefinition().Name);
            if (!index.TryAdd(name, path))
                Review("Assembly identity", $"{name}: {Path.GetRelativePath(run, index[name])} and {Path.GetRelativePath(run, path)}");
            if (dlls.Contains(path, StringComparer.OrdinalIgnoreCase))
                foreach (var handle in md.AssemblyReferences)
                    references.Add((name, md.GetString(md.GetAssemblyReference(handle).Name)));
        }
        foreach (var (assembly, dependency) in references.Distinct().Where(item => !index.ContainsKey(item.Dependency)))
            Review("Unresolved assembly reference", $"{assembly} references {dependency}. The runtime may provide it separately.");

        if (File.Exists(mp))
        {
            foreach (var harmony in dlls.Where(path => Path.GetFileName(path).Equals("0Harmony.dll", StringComparison.OrdinalIgnoreCase)))
                foreach (var missing in AssemblyAudit.MissingApiMethods(mp, harmony, "0Harmony", "HarmonyLib.AccessTools"))
                    Error("Harmony API binding", $"{Path.GetRelativePath(run, harmony)} lacks {missing} required by Multiplayer.");

            foreach (var session in AssemblyAudit.MissingSaveConstructors(mp, "Multiplayer.API.ExposableSession", "Verse.Map"))
                Error("Multiplayer session save binding", $"{session} requires a public constructor taking only Verse.Map.");
        }

        if (File.Exists(mp) && File.Exists(gameAssembly) && active.Contains("skyarkhangel.hsk"))
        {
            if (!AssemblyAudit.HasMethod(gameAssembly, "Verse.Building", "DeconstructibleBy", "Boolean", "RimWorld.Faction") ||
                !AssemblyAudit.HasMethod(mp, "Multiplayer.Client.Patches.HskWreckSalvagePatch", "Postfix", "Void", "Verse.Building", "Boolean&"))
                Error("Wreck salvage binding", "The runtime deconstruction method and the installed patch must both use the pinned boolean signature.");
            if (active.Overlaps(new[] { "ludeon.rimworld.ideology", "ludeon.rimworld.biotech", "ludeon.rimworld.anomaly" }) &&
                (!AssemblyAudit.HasMethod(gameAssembly, "RimWorld.CompPlantable", "<CompGetGizmosExtra>b__8_0", "Void") ||
                 !AssemblyAudit.HasMethod(gameAssembly, "RimWorld.CompPlantable", "<BeginTargeting>b__9_0", "Void", "Verse.LocalTargetInfo") ||
                 !AssemblyAudit.HasMethod(gameAssembly, "RimWorld.CompPlantable+<>c__DisplayClass9_0", "<BeginTargeting>b__3", "Void") ||
                 !AssemblyAudit.HasMethodWithImplFlags(mp, "Multiplayer.Client.Patches.HskPlantingGizmos", "ClearPlantingCells",
                     "Void", System.Reflection.MethodImplAttributes.NoInlining, "RimWorld.CompPlantable")))
                Error("Planting command binding", "The runtime planting, confirmation, and cancellation callbacks must match the synchronized patches.");
            if (active.Contains("ludeon.rimworld.ideology") &&
                !AssemblyAudit.HasMethod(gameAssembly, "RimWorld.CompAbilityEffect_StartRitual", "ConfirmationDialog", "Verse.Window",
                    "Verse.LocalTargetInfo", "System.Action"))
                Error("Ritual command binding", "The ritual confirmation callback must accept a target and a confirmation action.");
        }
        if (active.Contains("ceteam.combatextended") && active.Contains("rwmt.multiplayer"))
        {
            if (!index.TryGetValue("CombatExtended", out var ce))
                Error("CE bindings", "The active CE package does not expose CombatExtended.dll in its load folders.");
            else
                foreach (var method in new[] { "ToggleFireMode", "ToggleAimMode", "ChangeTargetMode" })
                    if (!AssemblyAudit.HasMethod(ce, "CombatExtended.CompFireModes", method, "Void"))
                        Error("CE bindings", $"Missing CompFireModes.{method}().");
        }

        var localFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in new[] { "rwmt.multiplayer", "skyarkhangel.rimthemeslite", "arandomkiwi.rimthemes", "dubwise.dubsmintminimap",
                     "dubwise.dubsmintmenus", "brrainz.cameraplus", "telefonmast.graphicssettings", "jaxe.rimhud" })
            if (installed.TryGetValue(id, out var directory))
                localFolders.Add(Path.GetFileName(directory));
        var hostConfigs = ReadConfigs("Host");
        var clientConfigs = ReadConfigs("Client");
        if (active.Contains("rwmt.multiplayer") && installed.TryGetValue(PerformanceOptimizerCompatibility.Package, out var optimizer))
        {
            var assemblies = ModAssemblies(optimizer, PerformanceOptimizerCompatibility.Package,
                    new Version(host.Version.Major, host.Version.Minor), active)
                .Where(path => Path.GetFileName(path).Equals(HskPerformanceOptimizerPolicy.AssemblyName, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (assemblies.Length != 1)
                Error("Performance Optimizer binary", $"Expected one active {HskPerformanceOptimizerPolicy.AssemblyName}, found {assemblies.Length}.");
            else
            {
                var inventory = PerformanceOptimizerCompatibility.ReadInventory(assemblies[0]);
                if (!inventory.Reviewed)
                    Error("Performance Optimizer binary", $"Unreviewed SHA-256 {inventory.Sha256}.");
                var left = hostConfigs.GetValueOrDefault(PerformanceOptimizerCompatibility.SettingsFile);
                var right = clientConfigs.GetValueOrDefault(PerformanceOptimizerCompatibility.SettingsFile);
                PerformanceOptimizerCompatibility.WriteReport(Path.Combine(run, "optimizer-audit.tsv"), inventory, left, right);
                foreach (var (role, settings) in new[] { ("Host", left), ("Client", right) })
                {
                    var unsafeSettings = PerformanceOptimizerCompatibility.UnsafeSettings(settings, inventory).ToArray();
                    if (unsafeSettings.Length > 0)
                        Error("Performance Optimizer simulation settings", $"{role}: {string.Join(", ", unsafeSettings)}.");
                }
            }
        }
        foreach (var file in hostConfigs.Keys.Union(clientConfigs.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(file => file, StringComparer.OrdinalIgnoreCase))
            if (!hostConfigs.TryGetValue(file, out var left) || !clientConfigs.TryGetValue(file, out var right) || !XNode.DeepEquals(left, right))
                Review("Config parity", file);

        int errors = results.Count(check => check.Error);
        string report = Path.Combine(run, "preflight.tsv");
        using (var writer = File.CreateText(report))
        {
            writer.WriteLine("Status\tCheck\tEvidence");
            foreach (var check in results.OrderByDescending(check => check.Error).ThenBy(check => check.Name, StringComparer.Ordinal))
                writer.WriteLine($"{(check.Error ? "Error" : "Review")}\t{check.Name}\t{check.Evidence}");
        }
        log.WriteLine($"Preflight: {active.Count} active packages, {dlls.Count} mod DLLs, {errors} errors, {results.Count - errors} review items. Report: {report}");
        return errors == 0;

        Dictionary<string, XElement?> ReadConfigs(string role)
        {
            string config = Path.Combine(run, role, "Config");
            var files = Directory.EnumerateFiles(config, "Mod_*.xml")
                .Where(path => !localFolders.Any(folder => Path.GetFileName(path).StartsWith($"Mod_{folder}_", StringComparison.OrdinalIgnoreCase)))
                .ToDictionary(path => Path.GetFileName(path), path => XDocument.Load(path).Root, StringComparer.OrdinalIgnoreCase);
            string hugs = Path.Combine(run, role, "HugsLib", "ModSettings.xml");
            if (File.Exists(hugs))
                files.Add("HugsLib/ModSettings.xml", XDocument.Load(hugs).Root);
            return files;
        }
    }

    private static (Version Version, string[] Ids) ReadMods(string path)
    {
        var config = XDocument.Load(path).Root;
        var version = (config?.Element("version")?.Value ?? "").Split(' ')[0];
        var ids = config?.Element("activeMods")?.Elements("li").Select(item => item.Value.Trim()).Where(id => id.Length > 0).ToArray();
        if (!Version.TryParse(version, out var parsed) || ids is not { Length: > 0 })
            throw new InvalidDataException($"Missing version or active packages in {path}.");
        return (parsed, ids);
    }
}
