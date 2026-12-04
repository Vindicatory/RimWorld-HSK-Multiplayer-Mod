using System.Text.Json;
using System.Xml.Linq;
using static HskLab.RngAudit.AssemblyAudit;

namespace HskLab.RngAudit;

public static partial class ProfileAudit
{
    public static void WriteCatalog(string run, TextWriter log)
    {
        run = Path.GetFullPath(run);
        var (gameVersion, ids) = ReadMods(Path.Combine(run, "Host", "Config", "ModsConfig.xml"));
        var active = ids.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var version = new Version(gameVersion.Major, gameVersion.Minor);
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(run, "manifest.json")));
        string? root = manifest.RootElement.TryGetProperty("hskRoot", out var hskPath) ? hskPath.GetString() : null;
        string mods = root == null ? "" : Path.Combine(root, "Mods");
        if (!Directory.Exists(mods))
            throw new InvalidDataException("The HSK checkout from manifest.json is required for the catalog audit.");

        var excluded = manifest.RootElement.TryGetProperty("multiplayerExcludedMods", out var entries)
            ? entries.EnumerateArray().Select(item => item.GetString()).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string?>(StringComparer.OrdinalIgnoreCase);
        string catalogPath = Path.Combine(run, "catalog-audit.tsv");
        string rngPath = Path.Combine(run, "catalog-rng-audit.tsv");
        string determinismPath = Path.Combine(run, "catalog-determinism-audit.tsv");
        using var catalog = File.CreateText(catalogPath);
        using var rng = File.CreateText(rngPath);
        using var determinism = File.CreateText(determinismPath);
        catalog.WriteLine("Package ID\tProfile status\tDLLs scanned\tRNG paths\tDeterminism findings");
        rng.WriteLine("Package ID\tProfile status\tAssembly\t" + AuditReport.Columns);
        var moduleIds = new CommandInventory.ModuleIds();
        determinism.WriteLine("Package ID\tProfile status\tAssembly\tCategory\tStatus\tMethod\tMethod token\tIL offset\tEvidence\tModule MVID");

        int packages = 0;
        int assemblies = 0;
        foreach (var mod in Directory.EnumerateDirectories(mods).OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
        {
            string about = Path.Combine(mod, "About", "About.xml");
            if (!File.Exists(about))
                continue;
            string? id = XDocument.Load(about).Root?.Element("packageId")?.Value.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(id))
                continue;
            var prospective = new HashSet<string>(active, StringComparer.OrdinalIgnoreCase) { id };
            var extraDlls = LoadFolders(mod, version, prospective)
                .SelectMany(folder => new[] { Path.Combine(folder, "AssembliesCompat"), Path.Combine(folder, "Plugins") })
                .Where(Directory.Exists).SelectMany(folder => Directory.EnumerateFiles(folder, "*.dll", SearchOption.AllDirectories));
            var regular = ModAssemblies(mod, id, version, prospective).ToArray();
            bool installed = active.Contains(id);
            var selected = (installed ? extraDlls : regular.Concat(extraDlls)).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
            if (installed && selected.Length == 0)
                continue;

            string status = installed ? "Supplemental DLLs" : excluded.Contains(id) ? "Excluded" : "Optional";
            var inputs = selected.Select(path => new AssemblyInput(path, id))
                .Concat(installed ? regular.Select(path => new AssemblyInput(path, id, ScanAsRoot: false)) : Array.Empty<AssemblyInput>()).ToArray();
            var findings = ScanProfile(inputs, includeOtherMethods: true, log.WriteLine);
            catalog.WriteLine($"{id}\t{status}\t{selected.Length}\t{findings.Rng.Count}\t{findings.Determinism.Count}");
            foreach (var row in findings.Rng)
                rng.WriteLine($"{id}\t{status}\t{Path.GetRelativePath(mods, row.AssemblyPath)}\t{AuditReport.Row(row)}");
            foreach (var row in findings.Determinism)
                determinism.WriteLine($"{id}\t{status}\t{Path.GetRelativePath(mods, row.AssemblyPath)}\t{row.Category}\t{row.Status}\t{row.Method}\t0x{row.MethodToken:X8}\tIL_{row.IlOffset:X4}\t{row.Evidence}\t{moduleIds.For(row.AssemblyPath)}");
            packages++;
            assemblies += selected.Length;
        }
        log.WriteLine($"Catalog audit: {packages} package rows, {assemblies} candidate DLLs. Report: {catalogPath}");
    }
}
