using System.Xml;
using HskLab.RngAudit;

bool profile = args.Length > 0 && args[0] == "--profile";
int pathIndex = profile ? 1 : 0;
bool includeOtherMethods = args.Length == pathIndex + 2 && args[^1] == "--all";
bool preflight = profile && args.Length == pathIndex + 2 && args[^1] == "--preflight";
bool catalog = profile && args.Length == pathIndex + 2 && args[^1] == "--catalog";
bool commands = profile && args.Length == pathIndex + 2 && args[^1] == "--commands";
if (args.Length != pathIndex + 1 && !includeOtherMethods && !preflight && !catalog && !commands)
{
    Console.Error.WriteLine("Usage: RngAudit <assembly.dll> [--all] or RngAudit --profile <run-path> [--all | --preflight | --catalog | --commands]");
    return 2;
}

try
{
    if (profile)
    {
        if (preflight)
            return ProfileAudit.WritePreflight(args[pathIndex], Console.Error) ? 0 : 1;
        if (commands)
            CommandInventory.Write(args[pathIndex], Console.Error);
        else if (catalog)
            ProfileAudit.WriteCatalog(args[pathIndex], Console.Error);
        else
            ProfileAudit.WriteReport(args[pathIndex], includeOtherMethods, Console.Error);
        return 0;
    }

    var findings = AssemblyAudit.Scan(args[pathIndex], includeOtherMethods);
    Console.WriteLine(AuditReport.Columns);
    foreach (var finding in findings)
        Console.WriteLine(AuditReport.Row(finding));
    Console.Error.WriteLine($"{findings.Count} candidate paths in {Path.GetFileName(args[pathIndex])}.");
    return 0;
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException or XmlException
    or InvalidDataException or System.Text.Json.JsonException)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
