using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YourPOS.Domain.Identity;
using YourPOS.Infrastructure.Persistence.Records;

namespace YourPOS.Infrastructure.Persistence.Configurations.Identity;

/// <summary>
/// <c>users</c> (DATABASE.md §3.8): never deleted; one role per user. <c>ux_users_username_ci</c> on
/// <c>lower(username)</c> is added by the migration; <c>trg_users_owner_invariant</c> lives in routines.sql.
/// </summary>
internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", table =>
        {
            table.HasCheckConstraint("ck_users_username_length", "char_length(username) BETWEEN 3 AND 32");
            table.HasCheckConstraint("ck_users_preferred_language", CheckSql.In("preferred_language", UiLanguages.All));
            table.HasCheckConstraint("ck_users_failed_login_count_nonneg", CheckSql.NonNegative("failed_login_count"));
        });
        builder.HasKey(user => user.Id).HasName("pk_users");
        builder.Property(user => user.Id).ValueGeneratedNever();
        builder.Property(user => user.Username).HasColumnName("username");
        builder.Property(user => user.MustChangePassword).HasSchemaDefault(false);
        builder.Property(user => user.FailedLoginCount).HasSchemaDefault(0);
        builder.Property(user => user.IsActive).HasSchemaDefault(true);
        builder.HasRowVersion();

        builder.HasOne<Role>().WithMany().HasForeignKey(user => user.RoleId)
            .HasConstraintName("fk_users_roles_role_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(user => user.RoleId).HasDatabaseName("ix_users_role_id");
    }
}

/// <summary><c>owner_recovery</c>: single row (SECURITY.md §5.5, DATABASE.md §3.8).</summary>
internal sealed class OwnerRecoveryConfiguration : IEntityTypeConfiguration<OwnerRecoveryRecord>
{
    public void Configure(EntityTypeBuilder<OwnerRecoveryRecord> builder)
    {
        builder.ToTable("owner_recovery", table =>
        {
            table.HasCheckConstraint("ck_owner_recovery_single_row", "id");
            table.HasCheckConstraint("ck_owner_recovery_failed_attempt_count_nonneg", CheckSql.NonNegative("failed_attempt_count"));
        });
        builder.HasKey(recovery => recovery.Id).HasName("pk_owner_recovery");
        builder.Property(recovery => recovery.Id).HasSchemaDefault(true);
    }
}

/// <summary>
/// <c>roles</c> (DATABASE.md §3.8): the three seeded system roles in V1. <c>ux_roles_name_ci</c> is added by the
/// migration. Permission links are configuration (CASCADE from the role, the only cascading FK, §2.6).
/// </summary>
internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("roles");
        builder.HasKey(role => role.Id).HasName("pk_roles");
        builder.Property(role => role.Id).ValueGeneratedNever();
        builder.Property(role => role.IsSystem).HasSchemaDefault(false);
        builder.HasRowVersion();

        builder.HasMany(role => role.Permissions).WithOne().HasForeignKey(link => link.RoleId)
            .HasConstraintName("fk_role_permissions_roles_role_id").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(role => role.Permissions).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

/// <summary><c>permissions</c>: migration-seeded reference data keyed by code (DATABASE.md §2.2, §10).</summary>
internal sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.ToTable("permissions", table =>
            table.HasCheckConstraint("ck_permissions_code_format", @"code ~ '^[a-z]+(\.[a-z]+)+$'"));
        builder.HasKey(permission => permission.Code).HasName("pk_permissions");
        builder.Property(permission => permission.Code).ValueGeneratedNever();
    }
}

/// <summary><c>role_permissions</c> (DATABASE.md §3.8).</summary>
internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable("role_permissions");
        builder.HasKey(link => new { link.RoleId, link.PermissionCode }).HasName("pk_role_permissions");
        builder.HasOne<Permission>().WithMany().HasForeignKey(link => link.PermissionCode)
            .HasConstraintName("fk_role_permissions_permissions_permission_code").OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(link => link.PermissionCode).HasDatabaseName("ix_role_permissions_permission_code");
    }
}
