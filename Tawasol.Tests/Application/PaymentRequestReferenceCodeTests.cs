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
using Tawasol.Application.Features.Donations.Commands.DonateToFund;
using Tawasol.Application.Features.Donations.Commands.GuestDonate;
using Tawasol.Application.Features.Donations.Queries.GetAdminDonations;
using Tawasol.Application.Features.Donations.Queries.TrackDonationByCode;
using Tawasol.Application.Features.Donations.Surplus;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;
using Xunit;

namespace Tawasol.Tests.Application;

// قرار محمود بعد تجربة التليفونين: كل طلب دفع مرسل يرجع بكود مرجعي
// ثابت سواء اتسجل على الحالة أو اترفض لأن حد دفع قبله/الحالة
// اكتملت/المبلغ أكبر من المتبقي، والكود يتلاقى عند الحكيم ويتتابع
// بيه، والتحويل لحالة مشابهة باختيار المتبرع الصريح بس — مفيش
// فائض صامت. ورد النجاح نفسه فيه بيانات شاشة نجاح محترمة.
public class PaymentRequestReferenceCodeTests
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
        public required DonateCommandHandler Donate { get; init; }
        public required DonateToFundCommandHandler Fund { get; init; }
        public required GuestDonateCommandHandler Guest { get; init; }
        public required SurplusCommandHandler Surplus { get; init; }
        public required GetAdminDonationsQueryHandler Admin { get; init; }
        public required TrackDonationByCodeQueryHandler Track { get; init; }

        public Case AddCase(decimal target)
        {
            var @case = new Case("حالة مشابهة", "وصف", null, target,
                CaseItemType.Monetary, Guid.NewGuid());
            @case.TransitionTo(CaseStatus.Researched);
            @case.TransitionTo(CaseStatus.Published);
            Cases.Add(@case);
            return @case;
        }

        public decimal PendingOn(Guid caseId) => Donations
            .Where(d => d.CaseId == caseId && d.Status == DonationStatus.Pending)
            .Sum(d => d.Amount ?? 0);
    }

    // حالة هدفها ١٢٠٠٠، مستلم ٥٥٠٠ ومتعهد ٦٥٠٠: فاضل صفر،
    // زي تجربة محمود بالظبط لما التاني أكد ولقى «الحالة اكتملت».
    private static Harness Build(decimal target = 12_000m, decimal collected = 5_500m)
    {
        var cases = new List<Case>();
        var donations = new List<Donation>();
        var method = new TransferMethod("InstaPay", "wasel@example", "واصل", 1);
        var unitOfWork = new FakeUnitOfWork();
        var options = Options.Create(new DonationOptions { RequireReceiptForCaseDonation = false });

        var mainCase = new Case("عملية", "وصف", null, target,
            CaseItemType.Monetary, Guid.NewGuid());
        mainCase.TransitionTo(CaseStatus.Researched);
        mainCase.TransitionTo(CaseStatus.Published);
        mainCase.CollectedAmount = collected;
        cases.Add(mainCase);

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
        donationRepo.Setup(r => r.GetByReferenceCodeAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string code, CancellationToken _) =>
            {
                var donation = donations.FirstOrDefault(
                    d => d.ReferenceCode == code);
                return donation is null
                    ? null
                    : new GuestDonationRow(
                        donation,
                        cases.FirstOrDefault(c => c.Id == donation.CaseId)?.Title,
                        cases.FirstOrDefault(
                            c => c.Id == donation.SurplusIntendedCaseId)?.Title);
            });
        donationRepo.Setup(r => r.GetAllFinancialAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => donations
                .Where(d => d.Type == DonationType.Financial).ToList());
        donationRepo.Setup(r => r.CountGuestDonationsAsync(
                It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);
        donationRepo.Setup(r => r.ReferenceCodeExistsAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string code, CancellationToken _) =>
                donations.Any(d => d.ReferenceCode == code));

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

        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetByCategoryAsync(
                It.IsAny<WalletCategory>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((WalletCategory category, CancellationToken _) =>
                new Wallet(category));

        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetRolesAsync(
                It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([CaseAccess.HakimRole]);
        users.Setup(r => r.GetByIdsAsync(
                It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<User>());

        var updates = new Mock<ICaseUpdateService>();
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

        return new Harness
        {
            Case = mainCase, Cases = cases, Method = method,
            Donations = donations,
            Donate = new DonateCommandHandler(
                donationRepo.Object, caseRepo.Object, unitOfWork, files.Object,
                updates.Object, options, null, transferRepo.Object, queueRepo.Object),
            Fund = new DonateToFundCommandHandler(
                walletRepo.Object, donationRepo.Object,
                Mock.Of<ITransactionRepository>(), files.Object, unitOfWork,
                updates.Object, caseRepo.Object, options, null,
                transferRepo.Object, queueRepo.Object),
            Guest = new GuestDonateCommandHandler(
                caseRepo.Object, donationRepo.Object, files.Object, unitOfWork,
                updates.Object, options, accessor.Object, null,
                transferRepo.Object, queueRepo.Object),
            Surplus = new SurplusCommandHandler(
                donationRepo.Object, caseRepo.Object, unitOfWork,
                updates.Object, null, queueRepo.Object),
            Admin = new GetAdminDonationsQueryHandler(
                donationRepo.Object, caseRepo.Object, users.Object),
            Track = new TrackDonationByCodeQueryHandler(
                donationRepo.Object, Mock.Of<IInKindDonationRepository>())
        };
    }

    private static FileModel Receipt() =>
        new(new MemoryStream(new byte[] { 1, 2, 3 }), "receipt.jpg", "image/jpeg");

    [Fact]
    public async Task Second_phone_confirming_a_completed_case_gets_a_code_awaiting_choice()
    {
        var h = Build();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        // الأول دفع آخر ٦٥٠٠ واتقبل: رد نجاح فيه كل بيانات الشاشة
        var firstResult = await h.Donate.Handle(new DonateCommand(
            first, 6_500m, h.Case.Id, null, Receipt: Receipt(),
            Purpose: DonationPurpose.Sadaqa,
            TransferMethodId: h.Method.Id), CancellationToken.None);
        Assert.True(firstResult.IsSuccess);
        var success = Assert.IsType<DonationConfirmationResult>(firstResult);
        Assert.False(success.NeedsDonorChoice);
        Assert.Equal("PendingHakimConfirmation", success.Outcome);
        Assert.Equal("Pending", success.Status);
        Assert.Equal(6_500m, success.Amount);
        Assert.Equal(h.Case.Id, success.CaseId);
        Assert.Equal(h.Case.Title, success.CaseTitle);
        Assert.Equal("Sadaqa", success.Purpose);
        Assert.Equal(h.Method.Id, success.TransferMethodId);
        Assert.Equal("InstaPay", success.TransferMethodKind);
        Assert.Equal("wasel@example", success.TransferMethodNumber);
        Assert.True(success.HasReceipt);
        Assert.False(string.IsNullOrWhiteSpace(success.ReferenceCode));
        Assert.Equal(success.ReferenceCode, success.TrackingCode);
        Assert.Contains(success.ReferenceCode!, success.TrackingPath!);
        Assert.Null(success.ConfirmDeadline);

        // التاني أكد تأكيد عادي (من غير alreadyPaid) والحالة اكتملت:
        // لازم يرجع بكود ثابت وحالة مهيكلة، مش «الحالة اكتملت» بس.
        var secondResult = await h.Donate.Handle(new DonateCommand(
            second, 6_500m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id), CancellationToken.None);
        Assert.True(secondResult.IsSuccess);
        var awaiting = Assert.IsType<DonationConfirmationResult>(secondResult);
        Assert.True(awaiting.NeedsDonorChoice);
        Assert.True(awaiting.IsSurplus);
        Assert.Equal("AwaitingDonorChoice", awaiting.Outcome);
        Assert.Equal("Pending", awaiting.Status);
        Assert.Equal(DonationQueueConversion.SurplusCaseCompleted,
            awaiting.ReasonCode);
        Assert.Equal(6_500m, awaiting.Amount);
        Assert.Null(awaiting.CaseId);
        Assert.Equal(h.Case.Id, awaiting.SurplusIntendedCaseId);
        Assert.Equal(h.Case.Title, awaiting.SurplusIntendedCaseTitle);
        Assert.True(awaiting.HasReceipt);
        Assert.Equal(h.Method.Id, awaiting.TransferMethodId);
        Assert.False(string.IsNullOrWhiteSpace(awaiting.ReferenceCode));
        Assert.NotEqual(success.ReferenceCode, awaiting.ReferenceCode);
        Assert.Contains("redirect_with_donor_consent", awaiting.SurplusOptions!);
        Assert.Contains("refund_via_administration", awaiting.SurplusOptions!);
        Assert.Contains(awaiting.ReferenceCode!, secondResult.Message);

        // مفيش فائض صامت: الطلب مش على حالة ولا صدقة عامة مؤكدة،
        // ومتبقي الحالة ما اتخصمش مرتين.
        var recorded = h.Donations.Single(d => d.DonorId == second);
        Assert.Null(recorded.CaseId);
        Assert.Equal(DonationStatus.Pending, recorded.Status);
        Assert.Equal(SurplusResolutionStatus.PendingDecision,
            recorded.SurplusResolution);
        Assert.False(string.IsNullOrWhiteSpace(recorded.ReceiptUrl));
        Assert.Equal(6_500m, h.PendingOn(h.Case.Id));
    }

    [Fact]
    public async Task Hakim_search_and_tracking_find_the_awaiting_choice_request_by_code()
    {
        var h = Build();
        await h.Donate.Handle(new DonateCommand(
            Guid.NewGuid(), 6_500m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id), CancellationToken.None);
        var second = await h.Donate.Handle(new DonateCommand(
            Guid.NewGuid(), 6_500m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id), CancellationToken.None);
        var code = Assert.IsType<DonationConfirmationResult>(second)
            .ReferenceCode!;

        // بحث الحكيم بالكود بيلاقي الطلب وبيبين حالته وسببه
        var admin = await h.Admin.Handle(new GetAdminDonationsQuery(
            Guid.NewGuid(), Search: code), CancellationToken.None);
        Assert.True(admin.IsSuccess);
        var item = admin.Data!.Items.Single();
        Assert.Equal(code, item.ReferenceCode);
        Assert.Equal(code, item.PaymentCode);
        Assert.True(item.NeedsDonorChoice);
        Assert.True(item.IsSurplus);
        Assert.Equal("AwaitingDonorChoice", item.Outcome);
        Assert.Equal(DonationQueueConversion.SurplusCaseCompleted,
            item.ReasonCode);
        Assert.Equal("PendingDecision", item.SurplusResolution);
        Assert.Equal(h.Case.Id, item.SurplusIntendedCaseId);
        Assert.Equal(h.Case.Title, item.SurplusIntendedCaseTitle);
        Assert.False(string.IsNullOrWhiteSpace(item.ReceiptUrl));
        Assert.Equal(h.Method.Id, item.TransferMethodId);
        Assert.Equal(6_500m, item.Amount);

        // المتابعة بالكود بترجع نفس الحالة والاختيارات
        var tracked = await h.Track.Handle(
            new TrackDonationByCodeQuery(code), CancellationToken.None);
        Assert.True(tracked.IsSuccess);
        Assert.Equal(code, tracked.Data!.ReferenceCode);
        Assert.True(tracked.Data.NeedsDonorChoice);
        Assert.Equal("AwaitingDonorChoice", tracked.Data.Outcome);
        Assert.Equal(DonationQueueConversion.SurplusCaseCompleted,
            tracked.Data.ReasonCode);
        Assert.Equal(h.Case.Title, tracked.Data.SurplusIntendedCaseTitle);
        Assert.Equal("InstaPay", tracked.Data.TransferMethodKind);
        Assert.Contains("redirect_with_donor_consent",
            tracked.Data.SurplusOptions!);
        Assert.True(tracked.Data.HasReceipt);
    }

    [Fact]
    public async Task Redirect_to_similar_case_by_explicit_choice_without_double_deduction()
    {
        var h = Build();
        await h.Donate.Handle(new DonateCommand(
            Guid.NewGuid(), 6_500m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id), CancellationToken.None);
        var secondDonor = Guid.NewGuid();
        var second = await h.Donate.Handle(new DonateCommand(
            secondDonor, 6_500m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id), CancellationToken.None);
        var awaiting = Assert.IsType<DonationConfirmationResult>(second);

        // حالة متبقيها ما يكفيش: التحويل بيترفض والطلب يفضل محتاج اختيار
        var small = h.AddCase(1_000m);
        var exceeds = await h.Surplus.Handle(new RedirectSurplusDonationCommand(
            awaiting.Data, null, small.Id, secondDonor), CancellationToken.None);
        Assert.False(exceeds.IsSuccess);
        Assert.Contains(SurplusCommandHandler.AmountExceedsTarget,
            exceeds.Errors!);
        Assert.Equal(0m, h.PendingOn(small.Id));

        // اختيار صريح لحالة مشابهة متبقيها يكفي: نفس الكود والإيصال
        var similar = h.AddCase(20_000m);
        var redirected = await h.Surplus.Handle(
            new RedirectSurplusDonationCommand(
                awaiting.Data, null, similar.Id, secondDonor),
            CancellationToken.None);
        Assert.True(redirected.IsSuccess);
        Assert.Equal(awaiting.ReferenceCode, redirected.Data!.PaymentCode);
        Assert.Equal("Redirected", redirected.Data.SurplusResolution);
        Assert.Equal("PendingHakimConfirmation", redirected.Data.Outcome);
        Assert.False(redirected.Data.NeedsDonorChoice);
        Assert.Equal(similar.Id, redirected.Data.CaseId);
        Assert.Equal(similar.Title, redirected.Data.CaseTitle);
        Assert.Equal(6_500m, redirected.Data.Amount);
        Assert.True(redirected.Data.HasReceipt);
        Assert.Equal(6_500m, h.PendingOn(similar.Id));
        Assert.Equal(6_500m, h.PendingOn(h.Case.Id));
        Assert.Equal(2, h.Donations.Count);

        // تكرار نفس التحويل: نفس النتيجة من غير خصم مكرر
        var replay = await h.Surplus.Handle(new RedirectSurplusDonationCommand(
            awaiting.Data, null, similar.Id, secondDonor), CancellationToken.None);
        Assert.True(replay.IsSuccess);
        Assert.Equal(6_500m, h.PendingOn(similar.Id));
        Assert.Equal(2, h.Donations.Count);
    }

    [Fact]
    public async Task Repeating_the_same_request_with_idempotency_key_returns_the_same_code()
    {
        var h = Build();
        await h.Donate.Handle(new DonateCommand(
            Guid.NewGuid(), 6_500m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id), CancellationToken.None);

        var donor = Guid.NewGuid();
        var command = new DonateCommand(
            donor, 6_500m, h.Case.Id, null, Receipt: Receipt(),
            IdempotencyKey: "second-phone-1",
            TransferMethodId: h.Method.Id);
        var first = await h.Donate.Handle(command, CancellationToken.None);
        var retry = await h.Donate.Handle(command, CancellationToken.None);

        var firstConfirmation =
            Assert.IsType<DonationConfirmationResult>(first);
        var retryConfirmation =
            Assert.IsType<DonationConfirmationResult>(retry);
        Assert.True(firstConfirmation.NeedsDonorChoice);
        Assert.Equal(firstConfirmation.Data, retryConfirmation.Data);
        Assert.Equal(firstConfirmation.ReferenceCode,
            retryConfirmation.ReferenceCode);
        Assert.Equal("AwaitingDonorChoice", retryConfirmation.Outcome);
        Assert.Equal(h.Case.Title,
            retryConfirmation.SurplusIntendedCaseTitle);
        // طلب واحد بس اتسجل للمتبرع التاني، ومفيش خصم مكرر
        Assert.Single(h.Donations, d => d.DonorId == donor);
        Assert.Equal(6_500m, h.PendingOn(h.Case.Id));
    }

    [Fact]
    public async Task Guest_and_fund_paths_record_awaiting_choice_and_rich_success()
    {
        var h = Build();
        await h.Donate.Handle(new DonateCommand(
            Guid.NewGuid(), 6_500m, h.Case.Id, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id), CancellationToken.None);

        // ضيف أكد على الحالة المكتملة: كود ثابت محتاج اختياره
        var guest = await h.Guest.Handle(new GuestDonateWithReceiptCommand(
            h.Case.Id, 6_500m, "fp", Receipt(),
            TransferMethodId: h.Method.Id,
            GuestDeviceHash: GuestFingerprint.ComputeDevice("device-1")),
            CancellationToken.None);
        Assert.True(guest.IsSuccess);
        Assert.True(guest.Data!.NeedsDonorChoice);
        Assert.Equal("AwaitingDonorChoice", guest.Data.Outcome);
        Assert.Equal(DonationQueueConversion.SurplusCaseCompleted,
            guest.Data.ReasonCode);
        Assert.Equal(6_500m, guest.Data.Amount);
        Assert.Equal(h.Case.Title, guest.Data.SurplusIntendedCaseTitle);
        Assert.True(guest.Data.HasReceipt);
        Assert.False(string.IsNullOrWhiteSpace(guest.Data.ReferenceCode));
        Assert.Contains(guest.Data.ReferenceCode, guest.Data.TrackingPath!);

        // مسار الصندوق على حالة مكتملة: نفس العقد
        var fund = await h.Fund.Handle(new DonateToFundCommand(
            Guid.NewGuid(), h.Case.Id, 6_500m, null, Receipt: Receipt(),
            TransferMethodId: h.Method.Id), CancellationToken.None);
        Assert.True(fund.IsSuccess);
        var fundConfirmation =
            Assert.IsType<DonationConfirmationResult>(fund);
        Assert.True(fundConfirmation.NeedsDonorChoice);
        Assert.Equal(DonationQueueConversion.SurplusCaseCompleted,
            fundConfirmation.ReasonCode);
        Assert.False(string.IsNullOrWhiteSpace(
            fundConfirmation.ReferenceCode));

        // تبرع عام ناجح: شاشة نجاح كاملة من غير حالة
        var general = await h.Guest.Handle(new GuestDonateCommand(
            Guid.Empty, 500m, "fp", TransferMethodId: h.Method.Id),
            CancellationToken.None);
        Assert.True(general.IsSuccess);
        Assert.False(general.Data!.NeedsDonorChoice);
        Assert.Equal("PendingHakimConfirmation", general.Data.Outcome);
        Assert.Equal("Pending", general.Data.Status);
        Assert.Equal(500m, general.Data.Amount);
        Assert.Equal("Sadaqa", general.Data.Purpose);
        Assert.Equal("InstaPay", general.Data.TransferMethodKind);
        Assert.False(string.IsNullOrWhiteSpace(general.Data.ReferenceCode));
        Assert.Contains(general.Data.ReferenceCode,
            general.Data.TrackingPath!);
    }
}
