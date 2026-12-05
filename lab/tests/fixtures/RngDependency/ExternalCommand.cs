namespace AuditFixtures
{
    public sealed class BindingArgument { }

    public static class ExternalCommand
    {
        public static T Bind<T>(object target, bool useVirtual) => (T)target;
        public static T Bind<T>(object target, bool useVirtual, BindingArgument[] arguments) => (T)target;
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
