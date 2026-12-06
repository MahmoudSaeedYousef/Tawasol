using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class VerificationReportAttachmentConfiguration : IEntityTypeConfiguration<VerificationReportAttachment>
{
    public void Configure(EntityTypeBuilder<VerificationReportAttachment> builder)
    {
        builder.ToTable("VerificationReportsAttachments"); // 👈 الاسم اللي اخترته بالظبط
        builder.HasKey(x => x.Id);
        builder.Property(x => x.FilePath).IsRequired();

        builder.HasOne<VerificationReport>()
            .WithMany(r => r.Attachments)
            .HasForeignKey(x => x.VerificationReportId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Property(x => x.Id).ValueGeneratedNever();

    }
}