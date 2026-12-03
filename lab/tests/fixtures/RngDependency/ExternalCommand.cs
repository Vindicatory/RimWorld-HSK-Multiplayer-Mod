namespace AuditFixtures
{
    public static class ExternalCommand
    {
        public static void ChangeForbidden() => Verse.ForbidUtility.SetForbidden(true);
    }
}

namespace Verse
{
    internal static class ForbidUtility
    {
        public static void SetForbidden(bool forbidden) { }
    }
}
