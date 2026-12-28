using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class CaseReportConfiguration : IEntityTypeConfiguration<CaseReport>
{
    public void Configure(EntityTypeBuilder<CaseReport> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.FamilyName)
            .HasMaxLength(CaseReport.MaxFamilyNameLength)
            .IsRequired();

        // الرقم بصيغته الموحدة 01xxxxxxxxx (11 رقم)
        builder.Property(x => x.ContactPhone)
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.Area)
            .HasMaxLength(CaseReport.MaxAreaLength)
            .IsRequired();

        builder.Property(x => x.NeedSummary)
            .HasMaxLength(CaseReport.MaxNeedSummaryLength)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        // هاش SHA-256 hex بس، عنوان الشبكة نفسه عمره ما بيتخزن
        builder.Property(x => x.IpHash)
            .HasMaxLength(CaseReport.MaxIpHashLength);

        // حد الرقم وتنبيه التكرار بيدوروا برقم التواصل، وقايمة
        // الحكيم وعدّاد الجديد بيدوروا بالحالة والأحدث أولاً،
        // وحد العنوان اليومي بيدور بالهاش والوقت
        builder.HasIndex(x => x.ContactPhone);
        builder.HasIndex(x => new { x.Status, x.CreatedAt });
        builder.HasIndex(x => new { x.IpHash, x.CreatedAt });
    }
}
