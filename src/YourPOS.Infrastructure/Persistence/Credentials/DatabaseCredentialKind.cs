namespace YourPOS.Infrastructure.Persistence.Credentials;

/// <summary>The PostgreSQL roles whose passwords are stored as DPAPI blobs in <c>config\</c> (SECURITY.md §10).</summary>
public enum DatabaseCredentialKind
{
    /// <summary><c>yourpos_app</c> — <c>db-app.cred</c> (Users: Read). The only one the normal app uses.</summary>
    App,

    /// <summary><c>yourpos_backup</c> — <c>db-backup.cred</c> (Users: Read). Phase 14.</summary>
    Backup,

    /// <summary><c>yourpos_owner</c> — <c>db-owner.cred</c> (admins only; elevated maintenance mode).</summary>
    Owner,

    /// <summary><c>postgres</c> — <c>db-superuser.cred</c> (admins only; installer/maintenance).</summary>
    Superuser,
}

public static class DatabaseCredentialFiles
{
    public static string FileNameFor(DatabaseCredentialKind kind) => kind switch
    {
        DatabaseCredentialKind.App => "db-app.cred",
        DatabaseCredentialKind.Backup => "db-backup.cred",
        DatabaseCredentialKind.Owner => "db-owner.cred",
        DatabaseCredentialKind.Superuser => "db-superuser.cred",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
