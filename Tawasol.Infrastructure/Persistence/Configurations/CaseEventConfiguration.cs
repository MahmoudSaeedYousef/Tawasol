using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class CaseEventConfiguration : IEntityTypeConfiguration<CaseEvent>
{
    public void Configure(EntityTypeBuilder<CaseEvent> builder)
    {
        builder.ToTable("CaseEvents");

        builder.Property(x => x.EventType).IsRequired().HasMaxLength(64);
        builder.Property(x => x.Summary).IsRequired().HasMaxLength(512);
        builder.Property(x => x.ActorRole).HasMaxLength(32);
        builder.Property(x => x.FromStatus).HasMaxLength(32);
        builder.Property(x => x.ToStatus).HasMaxLength(32);
        builder.Property(x => x.EntityType).HasMaxLength(64);
        builder.Property(x => x.Data).HasColumnType("nvarchar(max)");

        // السجل بيتمسح مع الحالة (قرار محمود)
        builder.HasOne<Case>()
            .WithMany()
            .HasForeignKey(x => x.CaseId)
            .OnDelete(DeleteBehavior.Cascade);

        // الترتيب الزمني للحالة الواحدة، والبحث بفاعل معيّن
        builder.HasIndex(x => new { x.CaseId, x.OccurredAt });
        builder.HasIndex(x => x.ActorId);
    }
}
