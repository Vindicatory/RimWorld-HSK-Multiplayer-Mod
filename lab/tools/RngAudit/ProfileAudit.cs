using System.Xml.Linq;
using static HskLab.RngAudit.AssemblyAudit;

namespace HskLab.RngAudit;

public static partial class ProfileAudit
{
    public static void WriteReport(string runPath, bool includeOtherMethods, TextWriter log)
    {
        runPath = Path.GetFullPath(runPath);
        var configPath = Path.Combine(runPath, "Host", "Config", "ModsConfig.xml");
        var config = XDocument.Load(configPath).Root!;
        var activeIds = config.Element("activeMods")?.Elements("li").Select(node => node.Value.Trim())
            .Where(id => id.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (activeIds == null || activeIds.Length == 0)
            throw new InvalidDataException($"No active mods listed in {configPath}.");

        string versionText = (config.Element("version")?.Value ?? "").Split(' ')[0];
        if (!Version.TryParse(versionText, out var version))
            throw new InvalidDataException($"Missing or invalid RimWorld version in {configPath}.");
        version = new Version(version.Major, version.Minor);

        string game = Path.Combine(runPath, "game");
        var installed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string directory in new[] { Path.Combine(game, "Data"), Path.Combine(game, "Mods") }.Where(Directory.Exists))
        {
            foreach (string mod in Directory.EnumerateDirectories(directory).OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                string about = Path.Combine(mod, "About", "About.xml");
                if (!File.Exists(about))
                    continue;
                string? id = XDocument.Load(about).Root?.Element("packageId")?.Value.Trim();
                if (!string.IsNullOrEmpty(id))
                    installed.TryAdd(id, mod);
            }
        }

        var active = activeIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var inputs = new List<AssemblyInput>();
        int missing = 0;
        foreach (string id in activeIds)
        {
            if (installed.TryGetValue(id, out string? mod))
                inputs.AddRange(ModAssemblies(mod, id, version, active).Select(path => new AssemblyInput(path, id)));
            else
            {
                missing++;
                log.WriteLine($"Active package not found in the prepared game: {id}");
            }
        }

        int modAssemblyCount = inputs.Count;
        if (modAssemblyCount == 0)
            throw new InvalidDataException($"No mod DLLs found for the active packages in {configPath}.");
        string vanilla = Path.Combine(game, "RimWorldWin64_Data", "Managed", "Assembly-CSharp.dll");
        if (File.Exists(vanilla))
            inputs.Add(new AssemblyInput(vanilla, "ludeon.rimworld", ScanAsRoot: false));

        log.WriteLine($"Auditing {modAssemblyCount} DLLs from {activeIds.Length - missing}/{activeIds.Length} active packages.");
        var (findings, determinism) = ScanProfile(inputs, includeOtherMethods, log.WriteLine, runPath);
        string report = Path.Combine(runPath, "rng-audit.tsv");
        using (var writer = File.CreateText(report))
        {
            writer.WriteLine("Package ID\tAssembly\t" + AuditReport.Columns);
            foreach (var finding in findings.OrderBy(finding => finding.HasRandScopeOnPath)
                         .ThenByDescending(finding => finding.LocalConditions.Count != 0)
                         .ThenBy(finding => finding.CallChain.Count))
                writer.WriteLine($"{finding.PackageId}\t{Path.GetRelativePath(runPath, finding.AssemblyPath)}\t{AuditReport.Row(finding)}");
        }
        log.WriteLine($"{findings.Count} candidate paths. Report: {report}");

        string determinismReport = Path.Combine(runPath, "determinism-audit.tsv");
        using (var writer = File.CreateText(determinismReport))
        {
            var moduleIds = new CommandInventory.ModuleIds();
            writer.WriteLine("Category\tStatus\tPackage ID\tAssembly\tMethod\tMethod token\tIL offset\tEvidence\tModule MVID");
            foreach (var finding in determinism)
                writer.WriteLine($"{finding.Category}\t{finding.Status}\t{finding.PackageId}\t{Path.GetRelativePath(runPath, finding.AssemblyPath)}"
                    + $"\t{finding.Method}\t0x{finding.MethodToken:X8}\tIL_{finding.IlOffset:X4}\t{finding.Evidence}\t{moduleIds.For(finding.AssemblyPath)}");
        }
        log.WriteLine($"{determinism.Count} determinism findings. Report: {determinismReport}");
    }

    private static IEnumerable<string> ModAssemblies(string mod, string packageId, Version version, HashSet<string> active)
    {
        var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var assemblyFolders = packageId.Equals("rwmt.multiplayer", StringComparison.OrdinalIgnoreCase)
            ? new[] { "Assemblies", "AssembliesCustom" }
            : new[] { "Assemblies" };
        foreach (string folder in LoadFolders(mod, version, active))
        {
            foreach (string assemblyFolder in assemblyFolders)
            {
                string directory = Path.Combine(folder, assemblyFolder);
                if (!Directory.Exists(directory))
                    continue;
                foreach (string path in Directory.EnumerateFiles(directory, "*.dll", SearchOption.AllDirectories)
                             .OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
                    paths[Path.Combine(assemblyFolder, Path.GetRelativePath(directory, path))] = path;
            }
        }
        return paths.Values;
    }

    private static IEnumerable<string> LoadFolders(string mod, Version version, HashSet<string> active)
    {
        var configPath = Path.Combine(mod, "LoadFolders.xml");
        if (File.Exists(configPath))
        {
            var versions = XDocument.Load(configPath).Root!;
            var selected = versions.Element($"v{version}");
            if (selected == null || !selected.Elements("li").Any())
                selected = versions.Elements().Select(node => (Node: node, Version: ParseVersion(node.Name.LocalName)))
                    .Where(item => item.Version != null && item.Version <= version)
                    .OrderByDescending(item => item.Version).Select(item => item.Node).FirstOrDefault()
                    ?? versions.Element("default");
            if (selected != null)
                return selected.Elements("li").Where(node => ConditionsMatch(node, active)).Select(node => ResolveModFolder(mod, node.Value.Trim()));
        }

        string? versionFolder = Directory.EnumerateDirectories(mod)
            .Select(path => (Path: path, Version: ParseVersion(Path.GetFileName(path))))
            .Where(item => item.Version != null)
            .OrderBy(item => item.Version > version)
            .ThenBy(item => item.Version > version ? item.Version : null)
            .ThenByDescending(item => item.Version)
            .Select(item => item.Path).FirstOrDefault();
        return versionFolder == null
            ? new[] { mod, Path.Combine(mod, "Common") }
            : new[] { mod, Path.Combine(mod, "Common"), versionFolder };
    }

    private static Version? ParseVersion(string text) =>
        Version.TryParse(text.TrimStart('v'), out var version) ? version : null;

    private static bool ConditionsMatch(XElement node, HashSet<string> active)
    {
        bool AnyActive(XAttribute attribute) => attribute.Value.Split(',').Any(id => active.Contains(id.Trim()));
        return (node.Attribute("IfModActive") is not { } required || AnyActive(required))
            && (node.Attribute("IfModNotActive") is not { } excluded || !AnyActive(excluded));
    }

    private static string ResolveModFolder(string mod, string folder)
    {
        if (folder is "/" or "\\")
            return mod;
        string path = Path.GetFullPath(Path.Combine(mod, folder));
        if (path != mod && !path.StartsWith(mod + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Load folder {folder} leaves mod directory {mod}.");
        return path;
    }
}
