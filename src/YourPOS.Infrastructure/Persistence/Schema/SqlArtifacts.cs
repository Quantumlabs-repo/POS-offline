namespace YourPOS.Infrastructure.Persistence.Schema;

/// <summary>
/// The shipped canonical SQL artifacts (DATABASE.md §13.1–13.2), embedded as resources so the deployer never depends
/// on files next to the executable. The dev/test bootstrap scripts are deliberately NOT embedded (never shipped).
/// </summary>
public static class SqlArtifacts
{
    public const string RoutinesResource = "YourPOS.Infrastructure.Persistence.Sql.routines.sql";
    public const string GrantsResource = "YourPOS.Infrastructure.Persistence.Sql.grants.sql";

    public static string Routines => Load(RoutinesResource);

    public static string Grants => Load(GrantsResource);

    private static string Load(string name)
    {
        using var stream = typeof(SqlArtifacts).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Embedded SQL artifact '{name}' is missing from the build.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
