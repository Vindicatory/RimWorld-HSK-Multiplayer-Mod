using System.Reflection.Emit;
using System.Reflection.Metadata.Ecma335;

namespace HskLab.RngAudit;

public static partial class AssemblyAudit
{
    private static void FindReplayContracts(Method[] methods, Method[] roots, List<DeterminismFinding> findings, string? run)
    {
        var types = methods.ToLookup(m => m.Key.Type);
        var peers = CommandInventory.RegisteredPeers(run);
        var modules = new CommandInventory.ModuleIds();
        var workers = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (run != null)
            foreach (string role in new[] { "Host", "Client" })
            {
                string path = Path.Combine(run, role, "Player.log");
                if (!File.Exists(path)) continue;
                foreach (string line in File.ReadLines(path))
                {
                    const string marker = " for type ";
                    int start = line.IndexOf(marker, StringComparison.Ordinal);
                    int end = line.LastIndexOf(" in assembly ", StringComparison.Ordinal);
                    if (!line.Contains("Registered a SyncWorker ") || start < 0 || end <= start + marker.Length) continue;
                    string type = line[(start + marker.Length)..end];
                    if (!workers.TryGetValue(type, out var seen)) workers[type] = seen = new();
                    if (!seen.Contains(role)) seen.Add(role);
                }
            }

        string Worker(string type) => workers.TryGetValue(type, out var roles)
            ? $"exact worker logged by {string.Join("/", roles)}" : "no exact worker in available peer logs";

        foreach (var group in roots.Where(m => m.Key.Name == ".ctor").GroupBy(m => (m.Input, m.Key.Type)))
        {
            var ctor = group.First();
            if (ctor.Details!.AbstractType || group.Any(m => m.Key.Signature.EndsWith("()")) || ctor.Key.Type == "RimWorld.Designator_Build") continue;
            string? parent = ctor.BaseType;
            var seen = new HashSet<string>();
            while (parent != null && seen.Add(parent) && parent != "Verse.Designator" && parent != "RimWorld.Designator_Build")
                parent = types[parent].FirstOrDefault()?.BaseType;
            if (parent is null || parent != "Verse.Designator" && parent != "RimWorld.Designator_Build") continue;
            findings.Add(Finding("Command reconstruction", ctor, 0,
                $"{ctor.Key.Type} -> {parent}: constructors require arguments; {Worker(ctor.Key.Type)}; check wire type and constructor arguments"));
        }

        // A saved object held by a second owner can be missing from an ID-based manager lookup.
        var owned = roots.Where(m => m.Key.Name.StartsWith("get_") && m.Details!.Instructions.Any(i =>
                i.Code == OpCodes.Ldfld && i.Symbol is FieldUse f && f.Type == m.Key.Type &&
                m.Key.Signature.EndsWith(":" + f.FieldType + "()") && types.Contains(f.FieldType)))
            .ToLookup(m => m.Key.Signature.Split(':', 3)[2][..^2]);
        var lookups = roots.Where(m => m.Key.Name.StartsWith("Get") && m.Key.Name.EndsWith("ById", StringComparison.OrdinalIgnoreCase)
                && m.Key.Signature.EndsWith("(Int32)") && m.Details!.Instructions.Any(i =>
                    i.Code == OpCodes.Ldfld || i.Code == OpCodes.Ldsfld || i.IsCall && i.Code != OpCodes.Newobj))
            .ToLookup(m => m.Key.Signature.Split(':', 3)[2].Split('(')[0]);
        foreach (var cmd in roots)
        {
            var key = (modules.For(cmd.Input.Path), MetadataTokens.GetToken(cmd.Handle).ToString("X8"));
            var registered = peers[key].Distinct().ToArray();
            if (registered.Length == 0 && !cmd.Details!.Attributes.Any(IsSyncAttribute)) continue;
            string parameters = cmd.Key.Signature[(cmd.Key.Signature.IndexOf('(') + 1)..^1];
            foreach (string type in parameters.Split(',').Distinct())
            foreach (var registry in lookups[type].Where(r => types[type].Any(t => t.Input == r.Input)))
            foreach (var getter in owned[type].Where(g => g.Key.Assembly != registry.Key.Assembly || g.BaseType == type))
                findings.Add(Finding("Command ownership", cmd, 0,
                    $"{cmd.FullName}({type}) -> {registry.FullName}; alternate owner {getter.FullName}; {Worker(type)}; " +
                    (registered.Length == 0 ? "attribute evidence" : $"command registered by {string.Join("/", registered)}") +
                    "; verify owner identity on replay"));
        }
    }
}
