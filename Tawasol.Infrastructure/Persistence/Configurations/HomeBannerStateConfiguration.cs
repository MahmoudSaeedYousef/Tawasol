using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class HomeBannerStateConfiguration : IEntityTypeConfiguration<HomeBannerState>
{
    public void Configure(EntityTypeBuilder<HomeBannerState> builder)
    {
        builder.HasKey(s => s.Id);

        builder.Property(s => s.EventKey)
            .IsRequired()
            .HasMaxLength(200);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(s => s.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // حالة واحدة لكل حدث بانر على الحساب: ده قيد المزامنة نفسه،
        // وجهازين بيكتبوا في نفس اللحظة واحد منهم بس اللي يكمل.
        builder.HasIndex(s => new { s.UserId, s.EventKey }).IsUnique();
    }
}
