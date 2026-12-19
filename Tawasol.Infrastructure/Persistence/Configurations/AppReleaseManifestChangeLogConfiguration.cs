using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class AppReleaseManifestChangeLogConfiguration
    : IEntityTypeConfiguration<AppReleaseManifestChangeLog>
{
    public void Configure(EntityTypeBuilder<AppReleaseManifestChangeLog> builder)
    {
        builder.ToTable("AppReleaseManifestChangeLogs");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Channel).IsRequired().HasMaxLength(32);
        builder.Property(x => x.Platform).IsRequired().HasMaxLength(32);
        builder.Property(x => x.Action).IsRequired().HasMaxLength(32);
        builder.Property(x => x.Reason).IsRequired().HasMaxLength(500);
        // لقطتا قبل/بعد كاملتين، فيهم الحمولة الموقّعة ونصوص البيان.
        builder.Property(x => x.BeforeJson).HasMaxLength(8000);
        builder.Property(x => x.AfterJson).IsRequired().HasMaxLength(8000);

        // السجل مربوط بالبيان ومبيتمسحش بمسحه.
        builder.HasOne<AppReleaseManifest>()
            .WithMany()
            .HasForeignKey(x => x.ManifestId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.Channel, x.Platform, x.ChangedAtUtc });
    }
}
