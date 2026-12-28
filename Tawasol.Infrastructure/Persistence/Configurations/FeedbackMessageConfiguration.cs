using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class FeedbackMessageConfiguration : IEntityTypeConfiguration<FeedbackMessage>
{
    public void Configure(EntityTypeBuilder<FeedbackMessage> builder)
    {
        builder.HasKey(x => x.Id);

        // النوع والحالة بيتخزنوا نصاً بأسمائهم في العقد
        // (DonationProblem / New ...) عشان القائمة تتقرأ زي ما هي
        builder.Property(x => x.Type)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.Message)
            .HasMaxLength(FeedbackMessage.MaxMessageLength)
            .IsRequired();

        builder.Property(x => x.ContactPhone)
            .HasMaxLength(20);

        builder.Property(x => x.DonationTrackingCode)
            .HasMaxLength(FeedbackMessage.MaxDonationTrackingCodeLength);

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(10)
            .IsRequired();

        // هاش SHA-256 hex بس، العنوان الخام ما بيتخزنش
        builder.Property(x => x.IpHash)
            .HasMaxLength(64);

        // قائمة الحكيم وعدّاد الجديد بيشتغلوا بالحالة والأحدث،
        // وحدود الإزعاج بتعدّ بهاش العنوان أو الرقم في نافذة زمنية
        builder.HasIndex(x => new { x.Status, x.CreatedAt });
        builder.HasIndex(x => new { x.Type, x.CreatedAt });
        builder.HasIndex(x => new { x.IpHash, x.CreatedAt });
        builder.HasIndex(x => new { x.ContactPhone, x.CreatedAt });
    }
}
