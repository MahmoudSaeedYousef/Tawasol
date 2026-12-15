using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Infrastructure.Persistence.Configurations;

// إعدادات تبرع الضيف (منفصلة عن DonationConfiguration عشان الملف الأصلي يفضل زي ما هو).
// العلاقة مع المستخدم بقت اختيارية لوحدها لأن DonorId بقى nullable،
// فمحتاجين هنا بس الكود المرجعي والبصمة.
public class DonationGuestConfiguration : IEntityTypeConfiguration<Donation>
{
    public void Configure(EntityTypeBuilder<Donation> builder)
    {
        // بصمة الجهاز لوحده: شاشة «أثري» بتدور بيها، والفهرس بيسرعها
        builder.Property(x => x.GuestDeviceHash).HasMaxLength(64);
        builder.HasIndex(x => new { x.GuestDeviceHash, x.CreatedAt });

        // الكود المرجعي اللي الحكيم بيطابق بيه التحويل: فريد لكل تبرع ضيف.
        // الفهرس مفلتر عشان كل التبرعات المسجلة عندها null.
        builder.Property(x => x.ReferenceCode).HasMaxLength(GuestReferenceCode.MaxLength);
        builder.HasIndex(x => x.ReferenceCode)
            .IsUnique()
            .HasFilter("[ReferenceCode] IS NOT NULL");

        // بصمة الجهاز/العنوان (هاش): سقف التبرعات اليومي لنفس الجهاز
        builder.Property(x => x.IdempotencyKey).HasMaxLength(200);
        builder.HasIndex(x => x.IdempotencyKey)
            .IsUnique()
            .HasFilter("[IdempotencyKey] IS NOT NULL");

        builder.Property(x => x.GuestFingerprint).HasMaxLength(64);
        builder.HasIndex(x => new { x.GuestFingerprint, x.CreatedAt });
    }
}
