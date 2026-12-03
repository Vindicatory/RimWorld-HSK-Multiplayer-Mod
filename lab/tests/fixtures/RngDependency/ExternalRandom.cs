namespace AuditFixtures;

public static class ExternalRandom
{
    public static int Choose(int count) => Random.Shared.Next(count);
    public static int Choose(string label) => label.Length;
}
