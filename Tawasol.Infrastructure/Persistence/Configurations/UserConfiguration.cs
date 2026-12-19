using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.HasKey(u => u.Id);

        // ===== تأكيد الهوية (صورة البطاقة) =====
        // الحالة نص مقروء زي باقي الحالات في المشروع، وصورة البطاقة مسارها بس
        // (الملف نفسه في /uploads/identity)، ومفيش أي حقل بيظهر في الردود العامة.
        builder.Property(u => u.IdentityStatus)
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasDefaultValue(Domain.Enums.UserIdentityStatus.NotSubmitted)
            .IsRequired();

        builder.Property(u => u.IdentityImageUrl)
            .HasMaxLength(300);

        builder.Property(u => u.IdentityImageContentType)
            .HasMaxLength(100);

        builder.Property(u => u.IdentityRejectedReason)
            .HasMaxLength(500);

        // طابور المراجعة بيدور على Pending، والفهرس بيسرعه
        builder.HasIndex(u => u.IdentityStatus);

        // موافقة الحكيم على التسجيل: الحالة نص مقروء، والقائم قبل
        // الميزة بياخد Approved من الـmigration فمحدش بيتحبس منتظر
        builder.Property(u => u.RegistrationStatus)
            .HasConversion<string>()
            .HasMaxLength(20)
            .HasDefaultValue(Domain.Enums.UserRegistrationStatus.Approved)
            .IsRequired();

        builder.Property(u => u.RegistrationRejectedReason)
            .HasMaxLength(500);

        // طابور طلبات التسجيل عند الحكيم بيدور على PendingApproval
        builder.HasIndex(u => u.RegistrationStatus);

        // سبب التعطيل اللي الحكيم بيكتبه: نص قصير، بيتشال لما الحساب يرجع شغال
        builder.Property(u => u.SuspensionReason)
            .HasMaxLength(500);

        // مكان المستخدم: محافظة وقرية/مركز، اختياري، بيظهر في /me
        builder.Property(u => u.Governorate)
            .HasMaxLength(PlaceName.MaxLength);

        builder.Property(u => u.Village)
            .HasMaxLength(PlaceName.MaxLength);

        // لغة الواجهة المحفوظة: ar أو en بس (التطبيع في الكيان نفسه)
        builder.Property(u => u.PreferredLanguage)
            .HasMaxLength(UserLanguage.MaxLength)
            .HasDefaultValue(UserLanguage.Arabic)
            .IsRequired();

        builder.Property(u => u.FullName)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(u => u.PhoneNumber)
            .IsRequired()
            .HasMaxLength(20);

        // رقم الهاتف هو اسم الدخول، فمينفعش يتكرر لحسابين
        builder.HasIndex(u => u.PhoneNumber).IsUnique();

        // جوب حذف الحسابات بيدور على المستحق بميعاد التنفيذ كل ساعة
        builder.HasIndex(u => u.ScheduledDeletionAt);
    }
}
