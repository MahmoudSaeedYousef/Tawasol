using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class DonationQueueEntryConfiguration : IEntityTypeConfiguration<DonationQueueEntry>
{
    public void Configure(EntityTypeBuilder<DonationQueueEntry> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.OwnerKey).IsRequired().HasMaxLength(80);
        builder.Property(x => x.GuestFingerprint).HasMaxLength(64);
        builder.Property(x => x.GuestDeviceHash).HasMaxLength(64);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(256);

        builder.HasOne<Case>().WithMany()
            .HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany()
            .HasForeignKey(x => x.DonorId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.CaseId);
        builder.HasIndex(x => x.DonorId);
        builder.HasIndex(x => new { x.CaseId, x.OwnerKey })
            .IsUnique().HasFilter("[Status] IN ('Waiting', 'Active')");
        builder.HasIndex(x => x.IdempotencyKey)
            .IsUnique().HasFilter("[IdempotencyKey] IS NOT NULL");
        builder.HasIndex(x => x.CompletedDonationId)
            .IsUnique().HasFilter("[CompletedDonationId] IS NOT NULL");
        builder.HasIndex(x => new { x.Status, x.ExpiresAtUtc });
        builder.HasIndex(x => new { x.CaseId, x.Status, x.JoinedAtUtc });
    }
}
