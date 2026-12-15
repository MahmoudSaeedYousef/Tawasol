using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class DonationHoldConfiguration : IEntityTypeConfiguration<DonationHold>
{
    public void Configure(EntityTypeBuilder<DonationHold> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Amount)
            .HasColumnType("decimal(18,2)");

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(16);

        builder.Property(x => x.OwnerKey)
            .IsRequired()
            .HasMaxLength(80);

        builder.Property(x => x.GuestFingerprint).HasMaxLength(64);
        builder.Property(x => x.GuestDeviceHash).HasMaxLength(64);
        builder.Property(x => x.TransferMethodKind).HasMaxLength(32);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(256);

        // حذف الحالة بيمسح حجوزاتها صراحة في DeleteCascade، وحذف
        // المستخدم بياخد حجوزاته المؤقتة معاه. طريقة التحويل بتتوقف
        // ومابتتمسحش، فـRestrict زي التبرعات.
        builder.HasOne<Case>()
            .WithMany()
            .HasForeignKey(x => x.CaseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.DonorId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<TransferMethod>()
            .WithMany()
            .HasForeignKey(x => x.TransferMethodId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.CaseId);
        builder.HasIndex(x => x.DonorId);
        builder.HasIndex(x => x.TransferMethodId);

        // حجز نشط واحد بس لنفس الشخص على نفس الحالة، على مستوى
        // الداتابيز نفسها، فوق قفل صف الحالة اللي بيحسم السباق.
        builder.HasIndex(x => new { x.CaseId, x.OwnerKey })
            .IsUnique()
            .HasFilter("[Status] = 'Active'");

        builder.HasIndex(x => x.IdempotencyKey)
            .IsUnique()
            .HasFilter("[IdempotencyKey] IS NOT NULL");

        // حجز واحد يتحوّل لتبرع واحد، وتبرع واحد مايجيش من حجزين
        builder.HasIndex(x => x.ConvertedDonationId)
            .IsUnique()
            .HasFilter("[ConvertedDonationId] IS NOT NULL");

        // جوب الانتهاء وحساب حضور الحالة
        builder.HasIndex(x => new { x.Status, x.ExpiresAtUtc });
        builder.HasIndex(x => new { x.CaseId, x.Status, x.ExpiresAtUtc });
    }
}
