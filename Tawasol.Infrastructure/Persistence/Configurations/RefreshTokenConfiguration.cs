using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.HasKey(x => x.Id);

        // يُحفظ SHA-256 للرمز (64 حرفاً hex) لا الرمز نفسه
        builder.Property(x => x.TokenHash)
            .IsRequired()
            .HasMaxLength(64);

        // هاش معرّف الجهاز (SHA-256 hex) لا المعرّف نفسه
        builder.Property(x => x.DeviceIdHash)
            .HasMaxLength(64);

        builder.HasIndex(x => x.TokenHash).IsUnique();
        builder.HasIndex(x => x.UserId);

        // عائلة الجلسة: كل تدوير بيصدر صف بنفس FamilyId، فالفهرس ده
        // اللي بيستخدمه إبطال عائلة جهاز واحد.
        builder.HasIndex(x => x.FamilyId);

        // «كل جلسات المستخدم غير المبطلة» هو استعلام الإبطال الشائع
        builder.HasIndex(x => new { x.UserId, x.RevokedAt });

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
