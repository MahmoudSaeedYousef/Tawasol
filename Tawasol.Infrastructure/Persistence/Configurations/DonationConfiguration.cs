using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class DonationConfiguration : IEntityTypeConfiguration<Donation>
{
    public void Configure(EntityTypeBuilder<Donation> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Amount)
            .HasColumnType("decimal(18,2)");

        builder.Property(x => x.Type)
            .HasConversion<string>();

        builder.Property(x => x.Status)
            .HasConversion<string>();

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.DonorId)
            .OnDelete(DeleteBehavior.Restrict);

        // قناة الدفع المختارة قبل التحويل (اختيارية): المعرّف مربوط بطريقة
        // التحويل، والنوع snapshot وقت التبرع عشان يفضل باين للحكيم حتى لو
        // الطريقة اتعدلت أو اتوقفت بعدين
        builder.Property(x => x.TransferMethodKind)
            .HasMaxLength(32);

        builder.HasOne<TransferMethod>()
            .WithMany()
            .HasForeignKey(x => x.TransferMethodId)
            .OnDelete(DeleteBehavior.Restrict);

        // فائض مستني قرار الحكيم: الحالة المقصودة للمراجعة بس، من غير
        // FK عشان حذف الحالة ما يمسحش سجل فلوس اتحوّلت فعلاً، والفهرس
        // بيخلي قائمة الفائض عند الحكيم سريعة.
        builder.Property(x => x.SurplusReason)
            .HasMaxLength(64);

        // من غير فهرس على Status: فهرس عليه بيغيّر نوع عموده
        // لـnvarchar(450) في موديل EF، وقائمة المعلّقة بتتقرأ كلها أصلاً.
        builder.HasIndex(x => x.SurplusIntendedCaseId);
    }
}
