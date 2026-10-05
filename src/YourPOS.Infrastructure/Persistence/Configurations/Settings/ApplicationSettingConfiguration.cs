using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YourPOS.Domain.Identity;
using YourPOS.Infrastructure.Persistence.Records;

namespace YourPOS.Infrastructure.Persistence.Configurations.Settings;

/// <summary><c>application_settings</c>: one typed JSON section per key (DATABASE.md §3.11, §11).</summary>
internal sealed class ApplicationSettingConfiguration : IEntityTypeConfiguration<ApplicationSettingRecord>
{
    public void Configure(EntityTypeBuilder<ApplicationSettingRecord> builder)
    {
        builder.ToTable("application_settings", table =>
            table.HasCheckConstraint("ck_application_settings_value_object", "jsonb_typeof(value) = 'object'"));
        builder.HasKey(setting => setting.Key).HasName("pk_application_settings");
        builder.Property(setting => setting.Key).ValueGeneratedNever();
        builder.Property(setting => setting.Value).HasColumnType(ColumnTypes.Jsonb);
        builder.Property(setting => setting.SchemaVersion).HasSchemaDefault(1);
        builder.HasRowVersion();

        builder.HasOne<User>().WithMany().HasForeignKey(setting => setting.UpdatedByUserId)
            .HasConstraintName("fk_application_settings_users_updated_by_user_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(setting => setting.UpdatedByUserId).HasDatabaseName("ix_application_settings_updated_by_user_id");
    }
}
