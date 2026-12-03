namespace HskLab.RngAudit;

internal static class AuditReport
{
    public const string Columns = "Category\tMethod token\tRNG call chain\tLocal conditions\tSimulation callers\tPush/Pop on path";

    public static string Row(RngFinding finding) =>
        $"{finding.Category}\t0x{finding.RootToken:X8}\t{string.Join(" -> ", finding.CallChain)}"
        + $"\t{string.Join(", ", finding.LocalConditions)}\t{string.Join(", ", finding.TickCallers)}\t{(finding.HasRandScopeOnPath ? "yes" : "no")}";
}
