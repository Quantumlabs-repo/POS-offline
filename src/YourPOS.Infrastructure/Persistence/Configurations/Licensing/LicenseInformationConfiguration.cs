using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YourPOS.Infrastructure.Persistence.Records;

namespace YourPOS.Infrastructure.Persistence.Configurations.Licensing;

/// <summary><c>license_information</c>: single-row, display-only, NON-AUTHORITATIVE (DATABASE.md §3.12).</summary>
internal sealed class LicenseInformationConfiguration : IEntityTypeConfiguration<LicenseInformationRecord>
{
    public void Configure(EntityTypeBuilder<LicenseInformationRecord> builder)
    {
        builder.ToTable("license_information", table =>
            table.HasCheckConstraint("ck_license_information_single_row", "id"));
        builder.HasKey(license => license.Id).HasName("pk_license_information");
        builder.Property(license => license.Id).HasSchemaDefault(true);
    }
}
