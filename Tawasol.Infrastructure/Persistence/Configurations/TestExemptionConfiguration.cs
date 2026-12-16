using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class TestExemptionConfiguration : IEntityTypeConfiguration<TestExemption>
{
    public void Configure(EntityTypeBuilder<TestExemption> builder)
    {
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Label)
            .IsRequired()
            .HasMaxLength(100);

        // هاش SHA-256 بصيغة hex: ٦٤ حرف بالضبط، والبصمة الخام
        // ما بتتخزنش في أي مكان.
        builder.Property(e => e.DeviceFingerprintHash)
            .HasMaxLength(64);

        // الحساب اتحذف = استثناؤه مالوش معنى وبيتشال معاه
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(e => e.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // جهاز واحد وحساب واحد مرة واحدة في القائمة. الفهرس
        // مفلتر لأن صفوف النوع التاني فيها null، والفهرس الفريد
        // العادي في SQL Server بيقبل null واحد بس.
        builder.HasIndex(e => e.DeviceFingerprintHash)
            .IsUnique()
            .HasFilter("[DeviceFingerprintHash] IS NOT NULL");
        builder.HasIndex(e => e.UserId)
            .IsUnique()
            .HasFilter("[UserId] IS NOT NULL");
    }
}
