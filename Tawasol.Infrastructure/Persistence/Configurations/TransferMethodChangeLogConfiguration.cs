using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence.Configurations;

public class TransferMethodChangeLogConfiguration : IEntityTypeConfiguration<TransferMethodChangeLog>
{
    public void Configure(EntityTypeBuilder<TransferMethodChangeLog> builder)
    {
        builder.ToTable("TransferMethodChangeLogs");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Action)
            .IsRequired()
            .HasMaxLength(32);

        // الحالة قبل وبعد بنفس حدود أعمدة طريقة التحويل نفسها
        builder.Property(x => x.OldKind).HasMaxLength(32);
        builder.Property(x => x.OldNumber).HasMaxLength(64);
        builder.Property(x => x.OldRecipientName).HasMaxLength(120);
        builder.Property(x => x.OldNoteInstruction).HasMaxLength(120);
        builder.Property(x => x.OldPaymentLink).HasMaxLength(512);

        builder.Property(x => x.NewKind)
            .IsRequired()
            .HasMaxLength(32);
        builder.Property(x => x.NewNumber)
            .IsRequired()
            .HasMaxLength(64);
        builder.Property(x => x.NewRecipientName).HasMaxLength(120);
        builder.Property(x => x.NewNoteInstruction).HasMaxLength(120);
        builder.Property(x => x.NewPaymentLink).HasMaxLength(512);

        // السجل مربوط بالطريقة، ومبيتمسحش بمسحها
        builder.HasOne<TransferMethod>()
            .WithMany()
            .HasForeignKey(x => x.TransferMethodId)
            .OnDelete(DeleteBehavior.Restrict);

        // عرض السجل: الأحدث الأول، وفلترة بطريقة واحدة لو اتطلبت
        builder.HasIndex(x => new { x.TransferMethodId, x.ChangedAt });
    }
}
