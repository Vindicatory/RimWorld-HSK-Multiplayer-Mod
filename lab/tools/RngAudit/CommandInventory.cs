using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Xml.Linq;

namespace HskLab.RngAudit;

public static class CommandInventory
{
    private const string Prefix = "HSK_COMMAND\t";
    private const string CaptureMarker = "HSK_COMMAND_FILE ";

    private sealed record Target(string Package, string Assembly, string ModuleId, string Token, string Signature)
    {
        public (string Module, string Token) Key => (ModuleId, Token);
        public bool HasMethod => Guid.TryParseExact(ModuleId, "D", out var id) && id != Guid.Empty &&
            Token.Length == 8 && Token.StartsWith("06", StringComparison.Ordinal);
    }

    private sealed record AuditEntry(string Scope, Target Target, string Evidence);
    private sealed record Registration(string Id, Target Target, string Kind, string Access);
    private sealed record Observation(string Kind, string Id, Target Target);
    private sealed record Peer(string Name, string? Fingerprint, List<Registration> Registry, List<Observation> Observations);

    internal sealed class ModuleIds
    {
        private readonly Dictionary<string, string> ids = new(StringComparer.OrdinalIgnoreCase);

        public string For(string path)
        {
            if (ids.TryGetValue(path, out var id))
                return id;
            using var stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            var metadata = pe.GetMetadataReader();
            id = metadata.GetGuid(metadata.GetModuleDefinition().Mvid).ToString("D");
            ids.Add(path, id);
            return id;
        }
    }

    internal static ILookup<(string Module, string Token), string> RegisteredPeers(string? run) =>
        (run == null ? Array.Empty<Peer>() : new[] { ReadPeer(run, "Host"), ReadPeer(run, "Client") })
            .SelectMany(peer => peer.Registry.Where(row => row.Target.HasMethod)
                .Select(row => (row.Target.Key, peer.Name))).ToLookup(row => row.Key, row => row.Name);

    public static void Write(string run, TextWriter log)
    {
        run = Path.GetFullPath(run);
        var auditPath = Path.Combine(run, "determinism-audit.tsv");
        if (!File.Exists(auditPath))
            ProfileAudit.WriteReport(run, includeOtherMethods: false, log);
        var audit = ReadAudit(auditPath).Concat(ReadAudit(Path.Combine(run, "catalog-determinism-audit.tsv"))).ToArray();
        var peers = new[] { ReadPeer(run, "Host"), ReadPeer(run, "Client") };
        var registrations = peers.SelectMany(peer => peer.Registry.Select(registration => (Peer: peer, Registration: registration))).ToArray();
        var byMethod = registrations.Where(row => row.Registration.Target.HasMethod)
            .ToLookup(row => row.Registration.Target.Key);
        var observations = peers.SelectMany(peer => peer.Observations.Select(observation => (Peer: peer, Observation: observation))).ToArray();
        var inputs = observations.Where(row => !row.Observation.Kind.EndsWith("-replay", StringComparison.Ordinal)).ToArray();
        var inputsByMethod = inputs.Where(row => row.Observation.Target.HasMethod)
            .ToLookup(row => row.Observation.Target.Key);
        var replays = observations.Where(row => row.Observation.Kind.EndsWith("-replay", StringComparison.Ordinal))
            .ToLookup(row => (row.Peer.Name, row.Observation.Id));
        var byPeerId = registrations.ToLookup(row => (row.Peer.Name, row.Registration.Id));

        string reportPath = Path.Combine(run, "command-inventory.tsv");
        using var report = File.CreateText(reportPath);
        report.WriteLine("Source\tProfile scope\tPackage ID\tAssembly\tModule MVID\tMethod token\tAction\tRegistration kind\tAccess\tHost IDs\tClient IDs\tObserved input\tReplay observed\tReview status\tEvidence");

        var candidates = audit.GroupBy(row => (row.Scope, row.Target))
            .OrderBy(group => group.Key.Scope, StringComparer.Ordinal)
            .ThenBy(group => group.Key.Target.Package, StringComparer.Ordinal)
            .ThenBy(group => group.Key.Target.Signature, StringComparer.Ordinal).ToArray();
        foreach (var group in candidates)
        {
            var (scope, target) = group.Key;
            var seenInputs = inputsByMethod[target.Key].ToArray();
            var matched = FindRegistrations(target, seenInputs);
            var status = matched.Length != 0 ? "Runtime registration observed" :
                scope == "Active" ? "Review entry point" : "Review in a matching profile";
            Print("Static audit", scope, target, matched, seenInputs, status, Join(group.Select(row => row.Evidence)));
        }

        foreach (var group in registrations.GroupBy(row => (row.Registration.Target, row.Registration.Kind, row.Registration.Access))
            .OrderBy(group => group.Key.Target.Package, StringComparer.Ordinal)
            .ThenBy(group => group.Key.Target.Signature, StringComparer.Ordinal))
        {
            var target = group.Key.Target;
            var seenInputs = inputsByMethod[target.Key];
            var status = group.Select(row => row.Peer.Name).Distinct().Count() == peers.Length ? "Needs gameplay fixture" :
                peers.All(peer => peer.Fingerprint != null) ? "Only one peer registered this entry" : "Waiting for peer registry";
            Print("Runtime registry", "Active", target, group, seenInputs, status, "");
        }

        var discovered = inputs.GroupBy(row => row.Observation.Target)
            .OrderBy(group => group.Key.Package, StringComparer.Ordinal)
            .ThenBy(group => group.Key.Signature, StringComparer.Ordinal).ToArray();
        foreach (var group in discovered)
        {
            var matched = FindRegistrations(group.Key, group);
            Print("Observed input", "Active", group.Key, matched, group,
                matched.Length > 0 ? "Runtime registration observed" : "Trace dispatch or classify as local", "");
        }

        WritePackages(run, candidates.Select(group => group.Key.Target.Package), registrations, discovered.Select(group => group.Key.Package));
        log.WriteLine($"{candidates.Length} distinct static candidate entries and {discovered.Length} observed input callbacks. Report: {reportPath}");
        foreach (var peer in peers)
            log.WriteLine(peer.Fingerprint == null ? $"{peer.Name}: waiting for a complete runtime registry." :
                $"{peer.Name}: {peer.Registry.Count} runtime registrations, fingerprint {peer.Fingerprint}.");
        if (peers.All(peer => peer.Fingerprint != null) && peers[0].Fingerprint != peers[1].Fingerprint)
            log.WriteLine("Host and client registry fingerprints differ. Compare IDs within each peer.");

        (Peer Peer, Registration Registration)[] FindRegistrations(Target target,
            IEnumerable<(Peer Peer, Observation Observation)> seenInputs) =>
            byMethod[target.Key].Concat(seenInputs.SelectMany(row => byPeerId[(row.Peer.Name, row.Observation.Id)]))
                .Distinct().ToArray();

        void Print(string source, string scope, Target target, IEnumerable<(Peer Peer, Registration Registration)> matched,
            IEnumerable<(Peer Peer, Observation Observation)> inputs, string status, string evidence)
        {
            var rows = matched.ToArray();
            string Ids(string name) => Join(rows.Where(row => row.Peer.Name == name).Select(row => row.Registration.Id));
            var replay = rows.SelectMany(row => replays[(row.Peer.Name, row.Registration.Id)]);
            report.WriteLine(string.Join("\t", new[] { source, scope, target.Package, target.Assembly, target.ModuleId,
                target.Token, target.Signature, Join(rows.Select(row => row.Registration.Kind)), Join(rows.Select(row => row.Registration.Access)),
                Ids("Host"), Ids("Client"), Join(inputs.Select(row => $"{row.Peer.Name}:{row.Observation.Kind}")),
                Join(replay.Select(row => $"{row.Peer.Name}:{row.Observation.Kind}")), status, evidence }));
        }
    }

    private static string Join(IEnumerable<string> entries) =>
        string.Join(" | ", entries.Distinct(StringComparer.Ordinal).OrderBy(value => value, StringComparer.Ordinal));

    private static IEnumerable<AuditEntry> ReadAudit(string path)
    {
        foreach (var row in ReadTable(path))
        {
            if (row.GetValueOrDefault("Category") != "Command sync")
                continue;
            yield return new AuditEntry(row.GetValueOrDefault("Profile status", "Active"),
                TargetFrom(row["Package ID"], row["Assembly"], row.GetValueOrDefault("Module MVID", ""),
                    row["Method token"], row["Method"]), $"{row["Status"]} {row["IL offset"]}: {row["Evidence"]}");
        }
    }

    private static IEnumerable<Dictionary<string, string>> ReadTable(string path)
    {
        if (!File.Exists(path))
            yield break;
        using var reader = OpenLog(path);
        var columns = reader.ReadLine()?.Split('\t');
        if (columns == null)
            yield break;
        while (reader.ReadLine() is { } line)
        {
            string[] cells = line.Split('\t');
            if (cells.Length == columns.Length)
                yield return columns.Zip(cells).ToDictionary(pair => pair.First, pair => pair.Second, StringComparer.Ordinal);
        }
    }

    private static Target TargetFrom(string package, string assembly, string moduleId, string token, string description) =>
        new(package.ToLowerInvariant(), assembly, moduleId.ToLowerInvariant(),
            token.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? token[2..].ToUpperInvariant() : token.ToUpperInvariant(), description);

    private static Peer ReadPeer(string run, string name)
    {
        string? fingerprint = null;
        var registry = new List<Registration>();
        var observations = new List<Observation>();
        bool complete = false;
        using var reader = OpenCapture(Path.Combine(run, name));
        if (reader != null)
        {
            while (reader.ReadLine() is { } line)
            {
                if (!line.StartsWith(Prefix, StringComparison.Ordinal))
                    continue;
                var cells = line.Split('\t');
                if (cells.Length == 3 && cells[1] == "BEGIN")
                {
                    var nextFingerprint = cells[2];
                    if (fingerprint != nextFingerprint)
                        observations.Clear();
                    fingerprint = nextFingerprint;
                    registry.Clear();
                    complete = false;
                }
                else if (cells.Length == 10 && cells[1] == "REG" && fingerprint != null && !complete)
                    registry.Add(new Registration(cells[2], TargetFrom(cells[3], cells[4], cells[5], cells[6], cells[8]), cells[7], cells[9]));
                else if (cells.Length == 4 && cells[1] == "END" && fingerprint == cells[2])
                    complete = cells[3] == registry.Count.ToString(CultureInfo.InvariantCulture) &&
                        registry.Select(row => row.Id).Distinct().Count() == registry.Count;
                else if (cells.Length == 10 && cells[1] == "OBS" && complete && cells[2] == fingerprint)
                    observations.Add(new Observation(cells[3], cells[4], TargetFrom(cells[5], cells[6], cells[7], cells[8], cells[9])));
            }
        }
        return complete ? new Peer(name, fingerprint, registry, observations) : new Peer(name, null, new(), new());
    }

    private static StreamReader? OpenCapture(string directory)
    {
        string playerLog = Path.Combine(directory, "Player.log");
        if (!File.Exists(playerLog))
            return null;
        string? capture = null;
        using (var reader = OpenLog(playerLog))
            while (reader.ReadLine() is { } line)
                if (line.StartsWith(CaptureMarker, StringComparison.Ordinal))
                    capture = line[CaptureMarker.Length..];
        if (capture == null)
            return OpenLog(playerLog);

        var capturePath = Path.Combine(directory, "HSK-CommandInventory.log");
        if (!File.Exists(capturePath))
            return null;
        var file = OpenLog(capturePath);
        if (file.ReadLine() == Prefix + "FILE\t" + capture)
            return file;
        file.Dispose();
        return null;
    }

    private static StreamReader OpenLog(string path) =>
        new(File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));

    private static void WritePackages(string run, IEnumerable<string> candidates,
        IEnumerable<(Peer Peer, Registration Registration)> registry, IEnumerable<string> inputs)
    {
        var active = XDocument.Load(Path.Combine(run, "Host", "Config", "ModsConfig.xml")).Root?
            .Element("activeMods")?.Elements("li").Select(node => node.Value.Trim().ToLowerInvariant()) ?? Enumerable.Empty<string>();
        var catalog = ReadTable(Path.Combine(run, "catalog-audit.tsv"));
        var packages = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var id in active)
            packages.TryAdd(id, "Active");
        foreach (var entry in catalog)
            packages.TryAdd(entry["Package ID"].ToLowerInvariant(), entry["Profile status"]);

        var candidateCounts = candidates.ToLookup(id => id, StringComparer.Ordinal);
        var inputCounts = inputs.ToLookup(id => id, StringComparer.Ordinal);
        var registrations = registry.ToLookup(row => row.Registration.Target.Package, StringComparer.Ordinal);
        using var writer = File.CreateText(Path.Combine(run, "command-inventory-packages.tsv"));
        writer.WriteLine("Package ID\tProfile scope\tStatic candidate entries\tHost registrations\tClient registrations\tObserved input callbacks");
        foreach (var id in packages.Keys.Concat(candidateCounts.Select(group => group.Key))
            .Concat(registrations.Select(group => group.Key)).Concat(inputCounts.Select(group => group.Key))
            .Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal))
        {
            int host = registrations[id].Count(row => row.Peer.Name == "Host");
            int client = registrations[id].Count(row => row.Peer.Name == "Client");
            writer.WriteLine(FormattableString.Invariant($"{id}\t{packages.GetValueOrDefault(id, "Unmapped")}\t{candidateCounts[id].Count()}\t{host}\t{client}\t{inputCounts[id].Count()}"));
        }
    }
}
