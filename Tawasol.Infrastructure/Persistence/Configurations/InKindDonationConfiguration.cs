using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class InKindDonationConfiguration : IEntityTypeConfiguration<InKindDonation>
{
    public void Configure(EntityTypeBuilder<InKindDonation> builder)
    {
        // فهرس للبحث عن تعهدات بند معيّن حسب الحالة
        builder.HasIndex(x => new { x.CaseItemId, x.Status });

        // الكود المرجعي: نفس طول كود التبرع، وفريد زي تبرعات الضيف.
        // الفلتر عشان الصفوف القديمة اللي لسه من غير كود ما تتعارضش مع بعضها
        // في الفهرس الفريد.
        builder.Property(x => x.ReferenceCode)
            .HasMaxLength(8);

        builder.Property(x => x.IdempotencyKey).HasMaxLength(200);
        builder.HasIndex(x => x.IdempotencyKey)
            .IsUnique()
            .HasFilter("[IdempotencyKey] IS NOT NULL");

        builder.HasIndex(x => x.ReferenceCode)
            .IsUnique()
            .HasFilter("[ReferenceCode] IS NOT NULL");
    }
}
