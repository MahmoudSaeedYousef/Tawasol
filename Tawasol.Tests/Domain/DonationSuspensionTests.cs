using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Xunit;

namespace Tawasol.Tests.Domain;

// تعليق عملية الدفع من الحكيم لنقص مرفقات: سبب مكتوب إلزامي،
// المبلغ محجوز (Pending)، مهلة إكمال 72 ساعة، إكمال برفع جديد،
// وبعد المهلة بترجع للحكيم من غير رفض تلقائي.
public class DonationSuspensionTests
{
    private static readonly DateTime Now = new(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);

    private static Donation Payment()
    {
        var donation = Donation.CreateFinancial(
            Guid.NewGuid(), 500m, proofPictureUrl: null, caseId: Guid.NewGuid());
        donation.SetReceipt(donation.DonorId!.Value, "receipts/old.jpg", "image/jpeg", Now);
        return donation;
    }

    [Fact]
    public void Suspending_requires_a_written_missing_reason()
    {
        var donation = Payment();

        Assert.Throws<DomainException>(() => donation.Suspend(null, Now));
        Assert.Throws<DomainException>(() => donation.Suspend("   ", Now));
        Assert.False(donation.IsSuspended);
    }

    [Fact]
    public void Suspending_keeps_it_pending_with_a_seventy_two_hour_completion_window()
    {
        var donation = Payment();

        donation.Suspend("  الإيصال قديم، ارفع إيصال التحويل الجديد  ", Now);

        Assert.Equal(DonationStatus.Pending, donation.Status);
        Assert.True(donation.IsSuspended);
        Assert.Equal("الإيصال قديم، ارفع إيصال التحويل الجديد", donation.SuspensionReason);
        Assert.Equal(Now.AddHours(72), donation.CompletionDeadlineUtc);
        Assert.True(donation.CanAttachReceiptByCode);
    }

    [Fact]
    public void Completing_attachments_by_a_new_upload_returns_it_to_the_hakim()
    {
        var donation = Payment();
        donation.Suspend("ناقص صورة الإيصال واضحة", Now);

        donation.SetReceiptByCode("receipts/new.jpg", "image/jpeg", Now.AddHours(5));

        Assert.False(donation.IsSuspended);
        Assert.Equal(Now.AddHours(5), donation.AttachmentsCompletedAtUtc);
        Assert.Null(donation.CompletionDeadlineUtc);
        Assert.Equal("receipts/new.jpg", donation.ReceiptUrl);
        // السبب بيفضل باين للحكيم يقارن بيه
        Assert.Equal("ناقص صورة الإيصال واضحة", donation.SuspensionReason);
    }

    [Fact]
    public void A_receipt_cannot_be_replaced_by_code_when_not_suspended()
    {
        var donation = Payment();

        Assert.False(donation.CanAttachReceiptByCode);
        Assert.Throws<DomainException>(() =>
            donation.SetReceiptByCode("receipts/new.jpg", "image/jpeg", Now));
    }

    [Fact]
    public void Reminder_then_return_to_hakim_without_auto_rejection()
    {
        var donation = Payment();
        donation.Suspend("ناقص مرفق", Now);

        Assert.Equal(DonationReminderAction.None,
            donation.NextReminderAction(Now.AddHours(47)));
        Assert.Equal(DonationReminderAction.CompletionReminder,
            donation.NextReminderAction(Now.AddHours(48)));

        donation.MarkCompletionReminderSent(Now.AddHours(48));
        Assert.Equal(DonationReminderAction.None,
            donation.NextReminderAction(Now.AddHours(60)));

        Assert.Equal(DonationReminderAction.ReturnToHakim,
            donation.NextReminderAction(Now.AddHours(72)));
        Assert.Equal(DonationStatus.Pending, donation.Status);

        donation.MarkSuspensionReturned(Now.AddHours(72));
        Assert.Equal(DonationReminderAction.None,
            donation.NextReminderAction(Now.AddYears(1)));
        Assert.Equal(DonationStatus.Pending, donation.Status);
        Assert.True(donation.IsSuspensionOverdue(Now.AddYears(1)));
    }

    [Fact]
    public void Extending_a_suspended_payment_is_fixed_and_resets_reminders()
    {
        var donation = Payment();
        donation.Suspend("ناقص مرفق", Now);
        donation.MarkCompletionReminderSent(Now.AddHours(48));
        donation.MarkSuspensionReturned(Now.AddHours(72));

        var extendedAt = Now.AddHours(80);
        donation.Extend(extendedAt);

        Assert.Equal(extendedAt.AddHours(72), donation.CompletionDeadlineUtc);
        Assert.Null(donation.CompletionReminderSentAtUtc);
        Assert.Null(donation.SuspensionReturnedAtUtc);
        Assert.True(donation.IsSuspended);
    }

    [Fact]
    public void A_decided_payment_cannot_be_suspended()
    {
        var donation = Payment();
        donation.Verify();

        Assert.Throws<DomainException>(() => donation.Suspend("ناقص", Now));
    }
}
