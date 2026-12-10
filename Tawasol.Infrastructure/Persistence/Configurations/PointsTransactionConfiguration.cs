using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class PointsTransactionConfiguration : IEntityTypeConfiguration<PointsTransaction>
{
    public void Configure(EntityTypeBuilder<PointsTransaction> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedOnAdd();

        // السبب ونوع المرجع محفوظين كأرقام، زي باقي الـ enums في المشروع:
        // Reason: 1 = تسليم مؤكد، 2 = تبرع مالي معتمد
        // ReferenceType: 1 = حالة، 2 = تعهد عيني، 3 = تبرع مالي
        builder.HasIndex(x => new { x.UserId, x.CreatedAt });
    }
}
