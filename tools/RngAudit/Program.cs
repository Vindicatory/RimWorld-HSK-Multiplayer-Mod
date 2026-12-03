using HskLab.RngAudit;

if (args.Length < 1 || args.Length > 2 || (args.Length == 2 && args[1] != "--all"))
{
    Console.Error.WriteLine("Usage: RngAudit <assembly.dll> [--all]");
    return 2;
}

try
{
    var findings = AssemblyAudit.Scan(args[0], includeOtherMethods: args.Length == 2);
    Console.WriteLine("Category\tMethod token\tRNG call chain\tLocal conditions\tSimulation callers\tPush/Pop on path");
    foreach (var finding in findings)
    {
        Console.WriteLine($"{finding.Category}\t0x{finding.RootToken:X8}\t{string.Join(" -> ", finding.CallChain)}"
            + $"\t{string.Join(", ", finding.LocalConditions)}\t{string.Join(", ", finding.TickCallers)}\t{(finding.HasRandScopeOnPath ? "yes" : "no")}");
    }
    Console.Error.WriteLine($"{findings.Count} candidate paths in {Path.GetFileName(args[0])}.");
    return 0;
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
