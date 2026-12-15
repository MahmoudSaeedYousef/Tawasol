using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class NotificationDeliveryAttemptConfiguration
    : IEntityTypeConfiguration<NotificationDeliveryAttempt>
{
    public void Configure(EntityTypeBuilder<NotificationDeliveryAttempt> builder)
    {
        builder.HasKey(a => a.Id);

        builder.HasOne<Notification>()
            .WithMany()
            .HasForeignKey(a => a.NotificationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(a => a.ErrorCode).HasMaxLength(64);
        builder.Property(a => a.ErrorMessage).HasMaxLength(500);
        builder.Property(a => a.ProviderMessageId).HasMaxLength(200);

        // قياس التسليم: لكل إشعار، ولكل مستخدم، وحسب النتيجة والوقت.
        builder.HasIndex(a => new { a.NotificationId, a.AttemptNumber });
        builder.HasIndex(a => new { a.UserId, a.AttemptedAtUtc });
        builder.HasIndex(a => new { a.Outcome, a.AttemptedAtUtc });
    }
}
