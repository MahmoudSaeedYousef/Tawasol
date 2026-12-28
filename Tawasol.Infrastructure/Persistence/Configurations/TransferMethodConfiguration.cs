using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class TransferMethodConfiguration : IEntityTypeConfiguration<TransferMethod>
{
    public void Configure(EntityTypeBuilder<TransferMethod> builder)
    {
        builder.ToTable("TransferMethods");

        builder.HasKey(x => x.Id);

        // النوع نص محدود الطول: نوع جديد بعدين ما يحتاجش تغيير في الداتابيز
        builder.Property(x => x.Kind)
            .IsRequired()
            .HasMaxLength(32);

        // الرقم نص: الأصفار البادئة جزء من الرقم، ولإنستاباي ممكن يكون
        // يوزرنيم/IPA أطول من رقم موبايل
        builder.Property(x => x.Number)
            .IsRequired()
            .HasMaxLength(64);

        builder.Property(x => x.RecipientName)
            .HasMaxLength(120);

        // كلمة/تعليمة الملاحظة الاختيارية لخانة ملاحظة التحويل
        builder.Property(x => x.NoteInstruction)
            .HasMaxLength(120);

        // رابط الدفع الاختياري اللي الحكيم يدخّله (ipn.eg لإنستاباي)
        builder.Property(x => x.PaymentLink)
            .HasMaxLength(512);

        // استعلام الصفحة العامة: المفعّل بس بترتيب العرض
        builder.HasIndex(x => new { x.IsEnabled, x.DisplayOrder });
    }
}
