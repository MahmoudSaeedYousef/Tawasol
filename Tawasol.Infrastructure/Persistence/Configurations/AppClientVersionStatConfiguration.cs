using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class AppClientVersionStatConfiguration
    : IEntityTypeConfiguration<AppClientVersionStat>
{
    public void Configure(EntityTypeBuilder<AppClientVersionStat> builder)
    {
        builder.ToTable("AppClientVersionStats");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Channel).IsRequired().HasMaxLength(32);
        builder.Property(x => x.Platform).IsRequired().HasMaxLength(32);

        // صف واحد لكل قناة/منصة/رقم إصدار/يوم: عدّ مجمّع بس.
        builder.HasIndex(x => new { x.Channel, x.Platform, x.VersionCode, x.DayUtc })
            .IsUnique();
    }
}
