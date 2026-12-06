using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class InKindDonationConfiguration : IEntityTypeConfiguration<InKindDonation>
{
    public void Configure(EntityTypeBuilder<InKindDonation> builder)
    {
        // فهرس للبحث عن تعهدات بند معيّن حسب الحالة
        builder.HasIndex(x => new { x.CaseItemId, x.Status });
    }
}
