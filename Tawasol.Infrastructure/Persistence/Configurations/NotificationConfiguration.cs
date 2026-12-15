using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.HasKey(n => n.Id);
        
        builder.Property(n => n.Title)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(n => n.Message)
            .IsRequired();

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(n => n.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(n => n.Type).HasMaxLength(64);
        builder.Property(n => n.GroupKey).HasMaxLength(160);
        builder.Property(n => n.EventKey).HasMaxLength(160);
        builder.Property(n => n.DecisionReason).HasMaxLength(64);
        builder.Property(n => n.PushTitle).HasMaxLength(200);
        builder.Property(n => n.LastPushErrorCode).HasMaxLength(64);
        builder.Property(n => n.LastPushError).HasMaxLength(500);
        builder.Property(n => n.PushProviderMessageId).HasMaxLength(200);
        builder.Property(n => n.SurfaceKey).HasMaxLength(160);

        // الموزّع بيدور على المستحق، والمحرك على سياق مستلم وحدث.
        builder.HasIndex(n => new { n.PushState, n.PushScheduledForUtc });
        builder.HasIndex(n => new { n.UserId, n.EventKey });
        builder.HasIndex(n => new { n.UserId, n.GroupKey });
        builder.HasIndex(n => new { n.UserId, n.SurfaceKey });

        // الحذف النهائي للحالة بيمسح إشعاراتها. مفيش FK مقصود:
        // الإشعار عمره ما يمنع حذف حالة، والحذف بيتم صريح في نفس الترانزاكشن.
        builder.HasIndex(n => n.CaseId);
    }
}
