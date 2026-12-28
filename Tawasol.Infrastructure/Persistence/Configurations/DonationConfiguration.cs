using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;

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

        // قناة الدفع المختارة قبل التحويل (إجبارية في التبرعات الجديدة):
        // المعرّف مربوط بطريقة التحويل، واللقطة كاملة وقت التبرع (النوع
        // والرقم/اليوزرنيم واسم المستلم وكلمة الملاحظة) عشان تفضل باينة
        // للحكيم حتى لو الطريقة اتعدلت أو اتوقفت بعدين
        builder.Property(x => x.TransferMethodKind)
            .HasMaxLength(32);

        builder.Property(x => x.TransferMethodNumber)
            .HasMaxLength(64);

        builder.Property(x => x.TransferMethodRecipientName)
            .HasMaxLength(120);

        builder.Property(x => x.TransferMethodNoteInstruction)
            .HasMaxLength(120);

        builder.Property(x => x.TransferMethodPaymentLink)
            .HasMaxLength(512);

        builder.HasOne<TransferMethod>()
            .WithMany()
            .HasForeignKey(x => x.TransferMethodId)
            .OnDelete(DeleteBehavior.Restrict);

        // فائض مستني قرار الحكيم: الحالة المقصودة للمراجعة بس، من غير
        // FK عشان حذف الحالة ما يمسحش سجل فلوس اتحوّلت فعلاً، والفهرس
        // بيخلي قائمة الفائض عند الحكيم سريعة.
        builder.Property(x => x.SurplusReason)
            .HasMaxLength(64);

        // مصير الفائض بالاسم زي باقي الحالات، ووقت طلب الاسترداد
        // والحسم عشان الحكيم يتابع الفائض بكود الدفع لحد ما يقفل.
        builder.Property(x => x.SurplusResolution)
            .HasConversion<string>()
            .HasMaxLength(32)
            .HasDefaultValue(SurplusResolutionStatus.None);

        // من غير فهرس على Status: فهرس عليه بيغيّر نوع عموده
        // لـnvarchar(450) في موديل EF، وقائمة المعلّقة بتتقرأ كلها أصلاً.
        builder.HasIndex(x => x.SurplusIntendedCaseId);

        // تعليق عملية الدفع لنقص مرفقات: السبب المكتوب من الحكيم
        builder.Property(x => x.SuspensionReason)
            .HasMaxLength(500);
    }
}
