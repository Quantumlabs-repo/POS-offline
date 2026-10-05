using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YourPOS.Domain.Documents;
using YourPOS.Infrastructure.Persistence.Records;

namespace YourPOS.Infrastructure.Persistence.Configurations.Documents;

/// <summary><c>document_counters</c>: gapless numbering (U2, DATABASE.md §6); one migration-seeded row per kind.</summary>
internal sealed class DocumentCounterConfiguration : IEntityTypeConfiguration<DocumentCounterRecord>
{
    public void Configure(EntityTypeBuilder<DocumentCounterRecord> builder)
    {
        builder.ToTable("document_counters", table =>
        {
            table.HasCheckConstraint("ck_document_counters_document_type", CheckSql.InCodes<DocumentKind>("document_type"));
            table.HasCheckConstraint("ck_document_counters_next_number_positive", CheckSql.Positive("next_number"));
        });
        builder.HasKey(counter => counter.DocumentType).HasName("pk_document_counters");
        builder.Property(counter => counter.DocumentType).ValueGeneratedNever();
    }
}

/// <summary><c>document_number_retirements</c>: restore-retired ranges (U2-R, DATABASE.md §6); append-only.</summary>
internal sealed class DocumentNumberRetirementConfiguration : IEntityTypeConfiguration<DocumentNumberRetirementRecord>
{
    public void Configure(EntityTypeBuilder<DocumentNumberRetirementRecord> builder)
    {
        builder.ToTable("document_number_retirements", table =>
        {
            table.HasCheckConstraint("ck_document_number_retirements_first_number_positive", CheckSql.Positive("first_number"));
            table.HasCheckConstraint("ck_document_number_retirements_range", "last_number >= first_number");
            table.HasCheckConstraint("ck_document_number_retirements_reason", CheckSql.InCodes<DocumentNumberRetirementReason>("reason"));
        });
        builder.HasKey(retirement => retirement.Id).HasName("pk_document_number_retirements");
        builder.Property(retirement => retirement.Id).ValueGeneratedNever();

        builder.HasOne<DocumentCounterRecord>().WithMany().HasForeignKey(retirement => retirement.DocumentType)
            .HasConstraintName("fk_document_number_retirements_document_counters_document_type").OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(retirement => retirement.DocumentType).HasDatabaseName("ix_document_number_retirements_document_type");
    }
}
