using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Moq;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Application.Features.Donations.Commands.Donate;
using Tawasol.Application.Features.Donations.Commands.GuestDonate;
using Tawasol.Application.Features.Donations.Commands.RejectDonation;
using Tawasol.Application.Features.Donations.Surplus;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Xunit;

namespace Tawasol.Tests.Application;

// طلب دفع اترفض بعد اكتمال الحالة في أي نسبة (مش نطاق طابور آخر
// ٢٥٪ بس): التأكيد العادي نفسه بيتسجل على المنصة بكود مرجعي ثابت
// محتاج اختيار المتبرع وإيصال محفوظ، يتحوّل لحالة تانية مشابهة
// باختياره الصريح مرة واحدة بس، أو يتطلب استرداده ويتابع عند
// الحكيم بالكود. مفيش فائض صامت ولا تحويل من غير اختيار.
public class SurplusResolutionTests
{
    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public Task BeginTransactionAsync(CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task CommitTransactionAsync(CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task RollbackTransactionAsync(CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task<int> SaveChangesAsync(CancellationToken ct = default) =>
            Task.FromResult(1);
        public void Dispose() { }
    }

    private sealed class Harness
    {
        public required Case Case { get; init; }
        public required List<Case> Cases { get; init; }
        public required TransferMethod Method { get; init; }
        public required List<Donation> Donations { get; init; }
        public required List<DonationQueueChangedDto> Broadcasts { get; init; }
        public required DonateCommandHandler Donate { get; init; }
        public required GuestDonateCommandHandler Guest { get; init; }
        public required SurplusCommandHandler Surplus { get; init; }
        public required RejectDonationCommandHandler Reject { get; init; }
        public required Mock<IDonationRepository> DonationRepo { get; init; }

        public Case AddCase(decimal target, decimal collected = 0m)
        {
            var @case = new Case("حالة مشابهة", "وصف", null, target,
                CaseItemType.Monetary, Guid.NewGuid());
            @case.TransitionTo(CaseStatus.Researched);
            @case.TransitionTo(CaseStatus.Published);
            @case.CollectedAmount = collected;
            Cases.Add(@case);
            return @case;
        }

        public decimal PendingOn(Guid caseId) => Donations
            .Where(d => d.CaseId == caseId && d.Status == DonationStatus.Pending)
            .Sum(d => d.Amount ?? 0);
    }

    // حالة هدفها ٢٠٠٠ واتجمع ١٠٠٠: فاضل ١٠٠٠ (٥٠٪، مفيش طابور)
    private static Harness Build()
    {
        var cases = new List<Case>();
        var donations = new List<Donation>();
        var broadcasts = new List<DonationQueueChangedDto>();
        var method = new TransferMethod("InstaPay", "user@example", null, 1);
        var unitOfWork = new FakeUnitOfWork();
        var options = Options.Create(new DonationOptions { RequireReceiptForCaseDonation = false });

        var harnessCases = cases;
        Case MakeCase(decimal target, decimal collected)
        {
            var @case = new Case("عملية", "وصف", null, target,
                CaseItemType.Monetary, Guid.NewGuid());
            @case.TransitionTo(CaseStatus.Researched);
            @case.TransitionTo(CaseStatus.Published);
            @case.CollectedAmount = collected;
            harnessCases.Add(@case);
            return @case;
        }
        var mainCase = MakeCase(2_000m, 1_000m);

        var caseRepo = new Mock<ICaseRepository>();
        caseRepo.Setup(r => r.GetByIdForUpdateAsync(
                It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) =>
                cases.FirstOrDefault(c => c.Id == id));
        caseRepo.Setup(r => r.GetByIdAsync(
                It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) =>
                cases.FirstOrDefault(c => c.Id == id));
        caseRepo.Setup(r => r.GetSuggestedOpenCaseAsync(
                It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Case?)null);

        var donationRepo = new Mock<IDonationRepository>();
        donationRepo.Setup(r => r.SumPendingByCaseAsync(
                It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => donations
                .Where(d => d.CaseId == id && d.Status == DonationStatus.Pending)
                .Sum(d => d.Amount ?? 0));
        donationRepo.Setup(r => r.AddAsync(
                It.IsAny<Donation>(), It.IsAny<CancellationToken>()))
            .Callback((Donation d, CancellationToken _) => donations.Add(d))
            .Returns(Task.CompletedTask);
        donationRepo.Setup(r => r.GetByIdempotencyKeyAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string key, CancellationToken _) =>
                donations.FirstOrDefault(d => d.IdempotencyKey == key));
        donationRepo.Setup(r => r.GetByIdForUpdateAsync(
                It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) =>
                donations.FirstOrDefault(d => d.Id == id));
        donationRepo.Setup(r => r.GetByReferenceCodeForUpdateAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string code, CancellationToken _) =>
                donations.FirstOrDefault(d => d.ReferenceCode == code));
        donationRepo.Setup(r => r.CountGuestDonationsAsync(
                It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);
        donationRepo.Setup(r => r.ReferenceCodeExistsAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var queueRepo = new Mock<IDonationQueueRepository>();
        queueRepo.Setup(r => r.ListLiveByCaseAsync(
                It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<DonationQueueEntry>());
        queueRepo.Setup(r => r.GetAudienceDonorIdsAsync(
                It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Guid>());

        var transferRepo = new Mock<ITransferMethodRepository>();
        transferRepo.Setup(r => r.GetByIdAsync(
                It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) =>
                id == method.Id ? method : null);

        var updates = new Mock<ICaseUpdateService>();
        updates.Setup(s => s.NotifyDonationQueueChangedAsync(
                It.IsAny<DonationQueueChangedDto>()))
            .Callback((DonationQueueChangedDto q) => broadcasts.Add(q))
            .Returns(Task.CompletedTask);
        updates.Setup(s => s.NotifyDonationQueueTurnStartedAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTime?>()))
            .Returns(Task.CompletedTask);
        updates.Setup(s => s.NotifyDonationPendingCreatedAsync(
                It.IsAny<Guid>(), It.IsAny<decimal>(), It.IsAny<Guid?>(),
                It.IsAny<Guid?>()))
            .Returns(Task.CompletedTask);
        updates.Setup(s => s.NotifyCaseAwaitingConfirmationAsync(
                It.IsAny<Guid>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                It.IsAny<string?>()))
            .Returns(Task.CompletedTask);
        updates.Setup(s => s.NotifyDonationRejectedAsync(
                It.IsAny<Guid?>(), It.IsAny<Guid>(), It.IsAny<string?>(),
                It.IsAny<Guid?>(), It.IsAny<decimal>()))
            .Returns(Task.CompletedTask);
        updates.Setup(s => s.NotifyNotificationCreatedAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<Guid?>()))
            .Returns(Task.CompletedTask);

        var files = new Mock<IFileService>();
        files.Setup(f => f.SaveFileAsync(
                It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync("/uploads/receipts/r1.jpg");
        files.Setup(f => f.SaveSniffedFileAsync(
                It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SavedFile("/uploads/receipts/r1.jpg", "image/jpeg"));

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["X-Device-Id"] = "device-1";
        var accessor = new Mock<IHttpContextAccessor>();
        accessor.Setup(a => a.HttpContext).Returns(httpContext);

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);
        var notificationRepo = new Mock<INotificationRepository>();
        var smart = new Mock<ISmartNotificationService>();

        return new Harness
        {
            Case = mainCase, Cases = cases, Method = method,
            Donations = donations, Broadcasts = broadcasts,
            Donate = new DonateCommandHandler(
                donationRepo.Object, caseRepo.Object, unitOfWork, files.Object,
                updates.Object, options, null, transferRepo.Object, queueRepo.Object),
            Guest = new GuestDonateCommandHandler(
                caseRepo.Object, donationRepo.Object, files.Object, unitOfWork,
                updates.Object, options, accessor.Object, null,
                transferRepo.Object, queueRepo.Object),
            Surplus = new SurplusCommandHandler(
                donationRepo.Object, caseRepo.Object, unitOfWork,
                updates.Object, null, queueRepo.Object),
            Reject = new RejectDonationCommandHandler(
                donationRepo.Object, caseRepo.Object, users.Object,
                notificationRepo.Object, smart.Object, unitOfWork,
                updates.Object, null, queueRepo.Object),
            DonationRepo = donationRepo
        };
    }

    private static FileModel Receipt() =>
        new(new MemoryStream(new byte[] { 1, 2, 3 }), "receipt.jpg", "image/jpeg");

    private static async Task<(Guid FirstDonor, Guid SecondDonor, Donation Surplus)>
        TwoPhonesEachPayingTheRemaining(Harness h)
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var firstResult = await h.Donate.Handle(new DonateCommand(
            first, 1_000m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id), CancellationToken.None);
        Assert.True(firstResult.IsSuccess);
        Assert.False(Assert.IsType<DonationConfirmationResult>(firstResult).IsSurplus);

        // التأكيد العادي التاني (من غير alreadyPaid) ما بيترفضش
        // من غير أثر: بيتسجل طلب دفع محتاج اختيار المتبرع بكود
        // مرجعي ثابت وبيانات مهيكلة، ومش بيتحول لأي حاجة بصمت.
        var secondResult = await h.Donate.Handle(new DonateCommand(
            second, 1_000m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id), CancellationToken.None);
        Assert.True(secondResult.IsSuccess);
        var confirmation = Assert.IsType<DonationConfirmationResult>(secondResult);
        Assert.True(confirmation.IsSurplus);
        Assert.True(confirmation.NeedsDonorChoice);
        Assert.Equal("AwaitingDonorChoice", confirmation.Outcome);
        Assert.Equal(DonationQueueConversion.SurplusCaseCompleted,
            confirmation.SurplusReason);
        Assert.Equal(DonationQueueConversion.SurplusCaseCompleted,
            confirmation.ReasonCode);
        Assert.Equal("PendingDecision", confirmation.SurplusResolution);
        Assert.Equal(h.Case.Id, confirmation.SurplusIntendedCaseId);
        Assert.Equal(h.Case.Title, confirmation.SurplusIntendedCaseTitle);
        Assert.Null(confirmation.CaseId);
        Assert.Equal(1_000m, confirmation.Amount);
        Assert.Equal("Pending", confirmation.Status);
        Assert.True(confirmation.HasReceipt);
        Assert.Equal(h.Method.Id, confirmation.TransferMethodId);
        Assert.False(string.IsNullOrWhiteSpace(confirmation.ReferenceCode));
        Assert.Equal(confirmation.ReferenceCode, confirmation.TrackingCode);
        Assert.Contains(confirmation.ReferenceCode!,
            confirmation.TrackingPath!);
        Assert.Contains("redirect_with_donor_consent", confirmation.SurplusOptions!);
        Assert.Contains("refund_via_administration", confirmation.SurplusOptions!);

        var surplus = h.Donations.Single(d => d.IsSurplus);
        Assert.Equal(surplus.ReferenceCode, confirmation.PaymentCode);
        Assert.Contains(surplus.ReferenceCode!, secondResult.Message);
        return (first, second, surplus);
    }

    [Fact]
    public async Task Two_donations_each_the_remaining_at_fifty_percent_second_is_surplus()
    {
        var h = Build();
        var (_, _, surplus) = await TwoPhonesEachPayingTheRemaining(h);

        // الأول على الحالة والتاني فائض بكود وإيصال محفوظ،
        // والمتبقي ما اتخصمش مرتين ولا الحالة عدّت هدفها.
        Assert.Equal(1_000m, h.PendingOn(h.Case.Id));
        Assert.Null(surplus.CaseId);
        Assert.Equal(h.Case.Id, surplus.SurplusIntendedCaseId);
        Assert.False(string.IsNullOrWhiteSpace(surplus.ReceiptUrl));
        Assert.Equal(SurplusResolutionStatus.PendingDecision,
            surplus.SurplusResolution);
        Assert.True(surplus.IsSurplusAwaitingDecision);
    }

    [Fact]
    public async Task Amount_exceeding_remaining_is_recorded_awaiting_choice_with_code()
    {
        // تجاوز المتبقي في التأكيد العادي (إيصال من غير alreadyPaid):
        // الطلب بيتسجل محتاج اختيار المتبرع بكود، مش خطأ نصي بس،
        // ومش بيتحول لصدقة عامة ولا حالة تانية بصمت.
        var h = Build();
        var donor = Guid.NewGuid();
        var tooMuch = await h.Donate.Handle(new DonateCommand(
            donor, 1_500m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id), CancellationToken.None);
        Assert.True(tooMuch.IsSuccess);
        var confirmation = Assert.IsType<DonationConfirmationResult>(tooMuch);
        Assert.True(confirmation.NeedsDonorChoice);
        Assert.Equal("AwaitingDonorChoice", confirmation.Outcome);
        Assert.Equal(DonationQueueConversion.SurplusAmountExceedsAvailable,
            confirmation.ReasonCode);
        Assert.False(string.IsNullOrWhiteSpace(confirmation.ReferenceCode));
        var recorded = h.Donations.Single();
        Assert.Null(recorded.CaseId);
        Assert.Equal(h.Case.Id, recorded.SurplusIntendedCaseId);
        Assert.Equal(SurplusResolutionStatus.PendingDecision,
            recorded.SurplusResolution);
        Assert.False(string.IsNullOrWhiteSpace(recorded.ReceiptUrl));
        Assert.Equal(0m, h.PendingOn(h.Case.Id));

        // من غير إيصال كمان الطلب المرسل بيرجع بكود، ويقدر يرفع
        // الإيصال بعدين بالكود وهو لسه محتاج اختيار.
        var h2 = Build();
        var noReceipt = await h2.Donate.Handle(new DonateCommand(
            donor, 1_500m, h2.Case.Id, null,
            TransferMethodId: h2.Method.Id), CancellationToken.None);
        Assert.True(noReceipt.IsSuccess);
        var noReceiptConfirmation =
            Assert.IsType<DonationConfirmationResult>(noReceipt);
        Assert.True(noReceiptConfirmation.NeedsDonorChoice);
        Assert.False(noReceiptConfirmation.HasReceipt);
        Assert.False(string.IsNullOrWhiteSpace(
            noReceiptConfirmation.ReferenceCode));
        Assert.True(h2.Donations.Single().CanAttachReceiptByCode);

        // اختيار «أتممت الدفع بالفعل» مع الإيصال لسه شغال زي ما هو
        var h3 = Build();
        var paid = await h3.Donate.Handle(new DonateCommand(
            donor, 1_500m, h3.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h3.Method.Id, AlreadyPaid: true),
            CancellationToken.None);
        Assert.True(paid.IsSuccess);
        var paidConfirmation = Assert.IsType<DonationConfirmationResult>(paid);
        Assert.True(paidConfirmation.IsSurplus);
        Assert.Equal(DonationQueueConversion.SurplusAmountExceedsAvailable,
            paidConfirmation.SurplusReason);
        Assert.False(string.IsNullOrWhiteSpace(
            h3.Donations.Single().ReceiptUrl));
        Assert.Equal(0m, h3.PendingOn(h3.Case.Id));
    }

    [Fact]
    public async Task Redirect_surplus_to_similar_case_once_only()
    {
        var h = Build();
        var (_, second, surplus) = await TwoPhonesEachPayingTheRemaining(h);
        var small = h.AddCase(500m);
        var similar = h.AddCase(3_000m);
        var other = h.AddCase(3_000m);

        // متبقي الحالة الجديدة ما يكفيش: الفائض يفضل محفوظ
        var exceeds = await h.Surplus.Handle(new RedirectSurplusDonationCommand(
            surplus.Id, null, small.Id, second), CancellationToken.None);
        Assert.False(exceeds.IsSuccess);
        Assert.Contains(SurplusCommandHandler.AmountExceedsTarget, exceeds.Errors!);
        Assert.True(surplus.IsSurplusAwaitingDecision);

        // مش صاحب الفائض ما يحرّكوش
        var forbidden = await h.Surplus.Handle(new RedirectSurplusDonationCommand(
            surplus.Id, null, similar.Id, Guid.NewGuid()), CancellationToken.None);
        Assert.False(forbidden.IsSuccess);
        Assert.Contains(SurplusCommandHandler.Forbidden, forbidden.Errors!);

        var redirected = await h.Surplus.Handle(new RedirectSurplusDonationCommand(
            surplus.Id, null, similar.Id, second), CancellationToken.None);
        Assert.True(redirected.IsSuccess);
        Assert.Equal("Redirected", redirected.Data!.SurplusResolution);
        Assert.Equal(similar.Id, redirected.Data.CaseId);
        Assert.Equal(surplus.ReferenceCode, redirected.Data.PaymentCode);
        Assert.Equal(similar.Id, surplus.CaseId);
        Assert.Equal(1_000m, h.PendingOn(similar.Id));
        Assert.False(surplus.IsSurplusAwaitingDecision);

        // نفس التحويل تاني: نفس النتيجة من غير خصم مكرر
        var replay = await h.Surplus.Handle(new RedirectSurplusDonationCommand(
            surplus.Id, null, similar.Id, second), CancellationToken.None);
        Assert.True(replay.IsSuccess);
        Assert.Equal(1_000m, h.PendingOn(similar.Id));
        Assert.Equal(2, h.Donations.Count);

        // تحويل تاني لحالة مختلفة بعد الحسم: مرفوض
        var again = await h.Surplus.Handle(new RedirectSurplusDonationCommand(
            surplus.Id, null, other.Id, second), CancellationToken.None);
        Assert.False(again.IsSuccess);
        Assert.Contains(SurplusCommandHandler.AlreadyResolved, again.Errors!);
        Assert.Equal(0m, h.PendingOn(other.Id));
    }

    [Fact]
    public async Task Refund_request_is_tracked_and_hakim_marks_refunded()
    {
        var h = Build();
        var (_, second, surplus) = await TwoPhonesEachPayingTheRemaining(h);

        var requested = await h.Surplus.Handle(new RequestSurplusRefundCommand(
            surplus.Id, null, second), CancellationToken.None);
        Assert.True(requested.IsSuccess);
        Assert.Equal("RefundRequested", requested.Data!.SurplusResolution);
        Assert.NotNull(requested.Data.SurplusRefundRequestedAtUtc);
        Assert.Contains(surplus.ReferenceCode!, requested.Message);
        Assert.True(surplus.IsSurplusAwaitingDecision);

        // تكرار الطلب ما بيغيّرش حاجة
        var repeat = await h.Surplus.Handle(new RequestSurplusRefundCommand(
            surplus.Id, null, second), CancellationToken.None);
        Assert.True(repeat.IsSuccess);
        Assert.Equal(requested.Data.SurplusRefundRequestedAtUtc,
            repeat.Data!.SurplusRefundRequestedAtUtc);

        var refunded = await h.Surplus.Handle(
            new MarkSurplusRefundedCommand(surplus.Id), CancellationToken.None);
        Assert.True(refunded.IsSuccess);
        Assert.Equal("Refunded", refunded.Data!.SurplusResolution);
        Assert.Equal(DonationStatus.Cancelled, surplus.Status);
        Assert.False(surplus.IsSurplusAwaitingDecision);

        // بعد الاسترداد مفيش تحويل
        var target = h.AddCase(3_000m);
        var redirect = await h.Surplus.Handle(new RedirectSurplusDonationCommand(
            surplus.Id, null, target.Id, second), CancellationToken.None);
        Assert.False(redirect.IsSuccess);
        Assert.Contains(SurplusCommandHandler.AlreadyResolved, redirect.Errors!);
    }

    [Fact]
    public async Task Guest_surplus_redirects_by_payment_code()
    {
        var h = Build();
        var first = Guid.NewGuid();
        await h.Donate.Handle(new DonateCommand(
            first, 1_000m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id), CancellationToken.None);

        var deviceHash = GuestFingerprint.ComputeDevice("device-1");
        var guest = await h.Guest.Handle(new GuestDonateWithReceiptCommand(
            h.Case.Id, 1_000m, "fp", Receipt(),
            TransferMethodId: h.Method.Id, AlreadyPaid: true,
            GuestDeviceHash: deviceHash),
            CancellationToken.None);
        Assert.True(guest.IsSuccess);
        Assert.True(guest.Data!.IsSurplus);
        Assert.Equal("PendingDecision", guest.Data.SurplusResolution);
        Assert.Equal(h.Case.Id, guest.Data.SurplusIntendedCaseId);

        var similar = h.AddCase(3_000m);
        var redirected = await h.Surplus.Handle(new RedirectSurplusDonationCommand(
            null, guest.Data.PaymentCode, similar.Id,
            GuestDeviceHash: deviceHash), CancellationToken.None);
        Assert.True(redirected.IsSuccess);
        Assert.Equal("Redirected", redirected.Data!.SurplusResolution);
        Assert.Equal(1_000m, h.PendingOn(similar.Id));
    }

    [Fact]
    public async Task Rejecting_the_first_pledge_reopens_the_case()
    {
        var h = Build();
        var (first, _, _) = await TwoPhonesEachPayingTheRemaining(h);
        var firstPledge = h.Donations.Single(d => d.DonorId == first);

        // استعلام الداتابيز قبل الحفظ لسه شايف التعهد معلّقاً
        // (الرفض لسه ما اتحفظش)، زي ما بيحصل على السيرفر بالظبط
        h.DonationRepo.Setup(r => r.SumPendingByCaseAsync(
                h.Case.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1_000m);
        var rejected = await h.Reject.Handle(
            new RejectDonationCommand(firstPledge.Id, "إيصال غير واضح"),
            CancellationToken.None);
        Assert.True(rejected.IsSuccess);
        Assert.Contains(h.Broadcasts,
            b => b.Reason == "case_reopened" && b.RemainingAmount == 1_000m);
        Assert.Equal(0m, h.PendingOn(h.Case.Id));

        // بعد الحفظ الاستعلام بيرجع يحسب من المعلّق فعلياً
        h.DonationRepo.Setup(r => r.SumPendingByCaseAsync(
                It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => h.Donations
                .Where(d => d.CaseId == id && d.Status == DonationStatus.Pending)
                .Sum(d => d.Amount ?? 0));

        // الحالة اتفتحت تاني: تبرع جديد قد المتبقي بيتقبل عليها عادي
        var third = await h.Donate.Handle(new DonateCommand(
            Guid.NewGuid(), 1_000m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id), CancellationToken.None);
        Assert.True(third.IsSuccess);
        Assert.False(Assert.IsType<DonationConfirmationResult>(third).IsSurplus);
        Assert.Equal(1_000m, h.PendingOn(h.Case.Id));
    }
}
