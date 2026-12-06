using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class VerificationReportConfiguration : IEntityTypeConfiguration<VerificationReport>
{
    public void Configure(EntityTypeBuilder<VerificationReport> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.FieldNotes)
            .IsRequired();

        builder.HasOne<Case>()
            .WithMany(c => c.VerificationReports) // 👈 لستة التقارير الجديدة
            .HasForeignKey(x => x.CaseId)         // 👈 شيلنا الـ Generic <VerificationReport> عشان يشيل الـ Unique constraint
            .OnDelete(DeleteBehavior.Cascade);
        
        builder.Property(x => x.Id).ValueGeneratedNever();
    }
}
