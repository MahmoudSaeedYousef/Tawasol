using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class CaseAttachmentConfiguration : IEntityTypeConfiguration<CaseAttachment>
{
    public void Configure(EntityTypeBuilder<CaseAttachment> builder)
    {
        builder.HasKey(x => x.Id);
        
        // Standard ID generation
        builder.Property(x => x.Id)
            .ValueGeneratedOnAdd();

        builder.Property(x => x.FileName)
            .IsRequired()
            .HasMaxLength(255);

        builder.Property(x => x.FilePath)
            .IsRequired()
            .HasMaxLength(500);

        builder.Property(x => x.FileType)
            .IsRequired()
            .HasMaxLength(100);

        // تصنيف المرفق: 0 صورة عرض، 1 مستند إثبات حساس.
        builder.Property(x => x.Kind)
            .IsRequired();

        // ترتيب الصور: 0 = الأول. كل المرفقات القديمة بتبدأ من 0 (ترتيب الإدخال)،
        // والقيمة دي جاية من الـ migration كـ default للصفوف الموجودة بس.

        // مسار الأصل قبل الطمس: اختياري، وبيتحفظ مرة واحدة للحكيم بس.
        builder.Property(x => x.OriginalFilePath).HasMaxLength(500);
        builder.Property(x => x.OriginalFileName).HasMaxLength(255);
        builder.Property(x => x.OriginalFileType).HasMaxLength(100);

        builder.HasOne<Case>()
            .WithMany(c => c.Attachments)
            .HasForeignKey(x => x.CaseId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
