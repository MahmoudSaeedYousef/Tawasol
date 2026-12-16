using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.ValueObjects;
using Xunit;

namespace Tawasol.Tests.Domain;

// تبرع الضيف: من غير أي بيانات شخصية (مفيش اسم ولا رقم ولا حساب).
// اللي بيعرّفه هو كود مرجعي قصير، ومش بيدخل في عدد المتبرعين قبل ما
// الحكيم يأكد التحويل، لكن مبلغه المعلق داخل في إجمالي المتعهد بيه
// المعروض لأنه بيقفل المتبقي في بوابة التعهد.
public class GuestDonationTests
{
    private static readonly Guid CaseId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private static Donation Guest(decimal amount = 500m, string code = "48293A") =>
        Donation.CreateGuest(amount, CaseId, code);

    [Fact]
    public void A_guest_donation_has_no_account_and_no_personal_data()
    {
        var donation = Guest();

        Assert.Null(donation.DonorId);
        Assert.True(donation.IsGuestDonation);
        Assert.Equal("48293A", donation.ReferenceCode);
        Assert.Equal(DonationType.Financial, donation.Type);
        Assert.Equal(DonationStatus.Pending, donation.Status);
        Assert.Equal(500m, donation.Amount);
        // مالوش اسم، فبيتعامل كمجول في أي عرض
        Assert.True(donation.IsAnonymous);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("4829")]        // أقصر من ٦
    [InlineData("123456")]      // فيها 1 (مش في الأبجدية)
    [InlineData("0O1I23")]      // الحروف الممنوعة
    [InlineData("4829-3A")]     // رمز مش من الأبجدية
    public void A_guest_donation_needs_a_readable_reference_code(string? code)
    {
        Assert.Throws<DomainException>(() => Donation.CreateGuest(500m, CaseId, code!));
    }

    [Fact]
    public void A_guest_donation_cannot_target_an_empty_case_id()
    {
        Assert.Throws<DomainException>(() => Donation.CreateGuest(500m, Guid.Empty, "482913"));
    }

    [Fact]
    public void A_guest_donation_without_an_amount_is_refused()
    {
        Assert.Throws<DomainException>(() => Donation.CreateGuest(0m, CaseId, "482913"));
    }

    [Fact]
    public void A_registered_donation_still_needs_a_donor()
    {
        Assert.Throws<DomainException>(() => new Donation(Guid.Empty, 500m, null, CaseId));
    }

    [Fact]
    public void The_reference_code_generator_avoids_confusing_characters()
    {
        for (var i = 0; i < 100; i++)
        {
            var code = GuestReferenceCode.Generate();

            Assert.Equal(6, code.Length);
            Assert.True(GuestReferenceCode.IsValid(code));
            Assert.DoesNotContain('0', code);
            Assert.DoesNotContain('O', code);
            Assert.DoesNotContain('1', code);
            Assert.DoesNotContain('I', code);
        }
    }

    [Fact]
    public void A_lowercase_code_is_normalised_to_uppercase()
    {
        var donation = Donation.CreateGuest(500m, CaseId, "ab34cd");

        Assert.Equal("AB34CD", donation.ReferenceCode);
    }

    [Fact]
    public void Guest_donations_count_in_the_pledged_amount()
    {
        var @case = new Case("عملية قلب", "وصف", null, 10_000m, CaseItemType.Monetary, Guid.NewGuid());

        @case.Donations.Add(Guest(1_500m));
        @case.Donations.Add(Donation.CreateFinancial(Guid.NewGuid(), 2_500m, null, @case.Id));

        // تبرع الضيف المعلق بيقفل المتبقي في بوابة التعهد، فلازم يدخل
        // في الرقم المعروض وإلا الحالة تعرض متبقي متاح والدفع يرجع فائض
        Assert.Equal(4_000m, @case.PledgedAmountFromDonations);
    }

    [Fact]
    public void A_pending_guest_donation_does_not_count_as_a_donor()
    {
        var @case = new Case("عملية قلب", "وصف", null, 10_000m, CaseItemType.Monetary, Guid.NewGuid());

        @case.Donations.Add(Guest(1_500m));

        Assert.Equal(0, @case.DonorsCount);
    }

    [Fact]
    public void A_guest_donation_counts_as_a_donor_only_after_the_hakim_confirms_it()
    {
        var @case = new Case("عملية قلب", "وصف", null, 10_000m, CaseItemType.Monetary, Guid.NewGuid());
        var guest = Guest(1_500m);
        @case.Donations.Add(guest);

        guest.Status = DonationStatus.Verified;

        Assert.Equal(1, @case.DonorsCount);
        // والمبلغ دخل المستلم، مش المتعهد بيه
        Assert.Equal(0m, @case.PledgedAmountFromDonations);
    }

    [Fact]
    public void A_registered_donor_counts_once_no_matter_how_many_donations()
    {
        var @case = new Case("عملية قلب", "وصف", null, 10_000m, CaseItemType.Monetary, Guid.NewGuid());
        var donorId = Guid.NewGuid();

        @case.Donations.Add(Donation.CreateFinancial(donorId, 1_000m, null, @case.Id));
        @case.Donations.Add(Donation.CreateFinancial(donorId, 1_000m, null, @case.Id));
        @case.Donations.Add(Guest(500m));

        Assert.Equal(1, @case.DonorsCount);
        Assert.Equal(2_500m, @case.PledgedAmountFromDonations);
    }

    [Fact]
    public void A_guest_donation_can_carry_a_receipt()
    {
        var donation = Guest();
        var uploadedAt = DateTime.UtcNow;

        donation.SetGuestReceipt("/uploads/receipts/abc.pdf", "application/pdf", uploadedAt);

        Assert.Equal("/uploads/receipts/abc.pdf", donation.ReceiptUrl);
        Assert.Equal("application/pdf", donation.ReceiptContentType);
        Assert.Equal(uploadedAt, donation.ReceiptUploadedAt);
    }

    [Fact]
    public void A_registered_donation_cannot_take_a_guest_receipt()
    {
        var donation = new Donation(Guid.NewGuid(), 500m, null, CaseId);

        Assert.Throws<DomainException>(() =>
            donation.SetGuestReceipt("/uploads/receipts/abc.pdf", "application/pdf", DateTime.UtcNow));
    }

    [Fact]
    public void A_guest_receipt_cannot_be_added_after_the_hakim_reviews_it()
    {
        var donation = Guest();
        donation.Status = DonationStatus.Verified;

        Assert.Throws<DomainException>(() =>
            donation.SetGuestReceipt("/uploads/receipts/abc.pdf", "application/pdf", DateTime.UtcNow));
    }

    [Fact]
    public void A_rejected_guest_donation_keeps_its_receipt_for_the_record()
    {
        var donation = Guest();
        donation.SetGuestReceipt("/uploads/receipts/abc.pdf", "application/pdf", DateTime.UtcNow);

        donation.Reject("مبلغ غير مطابق");

        // الإيصال بيفضل محفوظ (زي التبرع المسجل) عشان الحكيم يراجعه لو احتاجه
        Assert.Equal(DonationStatus.Rejected, donation.Status);
        Assert.Equal("/uploads/receipts/abc.pdf", donation.ReceiptUrl);
    }

    [Fact]
    public void A_pending_guest_pledge_covering_the_remaining_shows_as_pledged()
    {
        // سيناريو محمود: هدف ٢٠٠٠، مستلم ١٠٠٠، وتعهد ضيف معلق ١٠٠٠
        // بيغطي الباقي. المعروض لازم يقول متعهد بيه ١٠٠٠ ومتبقي صفر،
        // مش «متبقي ١٠٠٠ والتبرع مفتوح» وبعدين الدفع يرجع فائض.
        var @case = new Case("تجربة", "وصف", null, 2_000m, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        @case.AddContribution(1_000m);
        @case.Donations.Add(Donation.CreateGuest(1_000m, @case.Id, "48293A"));

        Assert.Equal(1_000m, @case.CollectedAmount);
        Assert.Equal(1_000m, @case.PledgedAmountFromDonations);
        Assert.Equal(0m, @case.TargetAmount
            - @case.CollectedAmount - @case.PledgedAmountFromDonations);
    }

    [Fact]
    public void Confirming_a_guest_donation_adds_to_collected_without_touching_pledged()
    {
        var @case = new Case("عملية قلب", "وصف", null, 10_000m, CaseItemType.Monetary, Guid.NewGuid());
        // الحالة لازم تكون منشورة عشان تقبل تحصيل (نفس شرط AddContribution)
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);

        var guest = Guest(1_500m);
        @case.Donations.Add(guest);

        // نفس اللي بيحصل في تأكيد الحكيم لتبرع ضيف
        @case.AddContribution(guest.Amount ?? 0);
        guest.Status = DonationStatus.Verified;

        Assert.Equal(1_500m, @case.CollectedAmount);
        Assert.Equal(0m, @case.PledgedAmountFromDonations);
        Assert.Equal(0m, @case.PledgedAmount);
    }
}
