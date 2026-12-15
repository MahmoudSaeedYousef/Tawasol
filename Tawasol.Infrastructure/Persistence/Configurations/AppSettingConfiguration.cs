using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class AppSettingConfiguration : IEntityTypeConfiguration<AppSetting>
{
    public void Configure(EntityTypeBuilder<AppSetting> builder)
    {
        // نوع القيمة ومجموعتها ووصفها: الشاشة بتعرض الإعداد في مكانه وبالشكل
        // المناسب من غير ما تعرف مفاتيحه.
        builder.Property(x => x.Type).IsRequired().HasMaxLength(20);
        builder.Property(x => x.Group).IsRequired().HasMaxLength(50);
        builder.Property(x => x.Description).HasMaxLength(500);

        // القراءة دايمًا بتيجي بالمجموعة أو بالمفتاح، والفهرس بيرتب الشاشة
        builder.HasIndex(x => x.Group);

        builder.ToTable("AppSettings");
        builder.HasKey(x => x.Key);
        builder.Property(x => x.Key).HasMaxLength(200);
        builder.Property(x => x.Value).IsRequired().HasMaxLength(2000);
    }
}
