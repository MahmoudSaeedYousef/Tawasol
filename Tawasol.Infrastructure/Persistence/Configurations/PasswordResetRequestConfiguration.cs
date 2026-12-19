using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class PasswordResetRequestConfiguration : IEntityTypeConfiguration<PasswordResetRequest>
{
    public void Configure(EntityTypeBuilder<PasswordResetRequest> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        // هاش SHA-256 hex بس، الرابط نفسه عمره ما بيتخزن
        builder.Property(x => x.TokenHash)
            .HasMaxLength(64);

        builder.Property(x => x.RejectionReason)
            .HasMaxLength(500);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // طابور الحكيم بيدور على Pending، وتأكيد الرابط بيدور بالهاش
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => x.TokenHash);
        builder.HasIndex(x => new { x.UserId, x.RequestedAtUtc });
    }
}
