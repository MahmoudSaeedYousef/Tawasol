using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class AppReleaseManifestConfiguration : IEntityTypeConfiguration<AppReleaseManifest>
{
    public void Configure(EntityTypeBuilder<AppReleaseManifest> builder)
    {
        builder.ToTable("AppReleaseManifests");
        builder.HasKey(x => x.Id);

        // بيان واحد لكل قناة/منصة.
        builder.HasIndex(x => new { x.Channel, x.Platform }).IsUnique();

        builder.Property(x => x.Channel).IsRequired().HasMaxLength(32);
        builder.Property(x => x.Platform).IsRequired().HasMaxLength(32);
        builder.Property(x => x.VersionName).IsRequired().HasMaxLength(32);
        builder.Property(x => x.Urgency).IsRequired().HasMaxLength(16);
        builder.Property(x => x.OperationalUrgency).HasMaxLength(16);
        builder.Property(x => x.ForceReasonCategory).HasMaxLength(32);
        builder.Property(x => x.DownloadUrl).IsRequired().HasMaxLength(1000);
        builder.Property(x => x.Sha256).IsRequired().HasMaxLength(64);
        builder.Property(x => x.SigningCertSha256).IsRequired().HasMaxLength(64);
        builder.Property(x => x.ReleaseNotesAr).IsRequired().HasMaxLength(1000);
        builder.Property(x => x.ReleaseNotesEn).HasMaxLength(1000);
        builder.Property(x => x.MessageAr).HasMaxLength(500);
        builder.Property(x => x.CriticalReasonAr).HasMaxLength(500);
        builder.Property(x => x.SupportUrl).HasMaxLength(1000);
        builder.Property(x => x.Abi).HasMaxLength(32);
        // توقيع Ed25519 بصيغة base64: 88 خانة.
        builder.Property(x => x.Signature).HasMaxLength(128);
        builder.Property(x => x.KeyId).HasMaxLength(64);
    }
}
