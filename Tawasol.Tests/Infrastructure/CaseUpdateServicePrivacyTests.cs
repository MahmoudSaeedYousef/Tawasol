using MediatR;
using Microsoft.AspNetCore.SignalR;
using Moq;
using Tawasol.Application.Common.Realtime;
using Tawasol.Application.Common.Security;
using Tawasol.Infrastructure.Hubs;
using Tawasol.Infrastructure.Services;
using Xunit;

namespace Tawasol.Tests.Infrastructure;

// قواعد الخصوصية في أحداث الريل تايم: الاسم الحقيقي و DonorId بيروحوا للحكيم
// ولصاحب الطلب بس، ومجموعة الحالة بتاخد نسخة من غيرهم.
public class CaseUpdateServicePrivacyTests
{
    private sealed class Capture
    {
        public List<CaseEventEnvelope> Envelopes { get; } = [];
        public List<IReadOnlyList<string>> Groups { get; } = [];

        public CaseUpdateService BuildService()
        {
            var client = new Mock<ICaseClient>();
            client
                .Setup(c => c.ReceiveCaseEvent(It.IsAny<CaseEventEnvelope>()))
                .Callback<CaseEventEnvelope>(Envelopes.Add)
                .Returns(Task.CompletedTask);

            var clients = new Mock<IHubClients<ICaseClient>>();
            clients
                .Setup(c => c.Groups(It.IsAny<IReadOnlyList<string>>()))
                .Callback<IReadOnlyList<string>>(Groups.Add)
                .Returns(client.Object);

            var hub = new Mock<IHubContext<CaseHub, ICaseClient>>();
            hub.SetupGet(h => h.Clients).Returns(clients.Object);

            return new CaseUpdateService(hub.Object, Mock.Of<IMediator>());
        }
    }

    // قراءة حقل من بيانات الحدث (نوع مجهول) بالريفلكشن
    private static object? Read(object data, string propertyName) =>
        data.GetType().GetProperty(propertyName)?.GetValue(data);

    [Fact]
    public async Task An_anonymous_pledge_never_sends_the_real_name_to_the_case_group()
    {
        var caseId = Guid.NewGuid();
        var donorId = Guid.NewGuid();
        var capture = new Capture();
        var service = capture.BuildService();

        await service.NotifyPledgeCreatedAsync(
            caseId, Guid.NewGuid(), donorId, "أحمد محمود", "بطاطين", 3, isAnonymous: true);

        Assert.Equal(2, capture.Envelopes.Count);

        // النسخة الأولى: للحكيم وللمتعهد نفسه، وفيها الاسم الحقيقي
        Assert.Contains("role:Hakim", capture.Groups[0]);
        Assert.Contains($"user:{donorId}", capture.Groups[0]);
        Assert.Equal("أحمد محمود", Read(capture.Envelopes[0].Data, "DonorName"));

        // النسخة التانية: لمجموعة الحالة، فيها النص البديل ومن غير أي معرّف للشخص
        Assert.Contains($"case:{caseId}", capture.Groups[1]);
        Assert.Equal(DonorVisibility.AnonymousPledgeLabel, Read(capture.Envelopes[1].Data, "DonorName"));
        Assert.Null(Read(capture.Envelopes[1].Data, "DonorId"));
    }

    [Fact]
    public async Task A_rejected_pledge_sends_the_donor_id_only_to_the_hakim_and_the_donor()
    {
        var caseId = Guid.NewGuid();
        var donorId = Guid.NewGuid();
        var capture = new Capture();
        var service = capture.BuildService();

        await service.NotifyPledgeRejectedAsync(
            caseId, Guid.NewGuid(), Guid.NewGuid(), donorId,
            reason: "الكمية مش مطابقة للطلب", itemName: "بطاطين", quantity: 3);

        Assert.Equal(2, capture.Envelopes.Count);

        Assert.Contains($"user:{donorId}", capture.Groups[0]);
        Assert.Equal(donorId, Read(capture.Envelopes[0].Data, "DonorId"));
        Assert.Equal("الكمية مش مطابقة للطلب", Read(capture.Envelopes[0].Data, "Reason"));

        Assert.Contains($"case:{caseId}", capture.Groups[1]);
        Assert.Null(Read(capture.Envelopes[1].Data, "DonorId"));
        Assert.Equal("الكمية مش مطابقة للطلب", Read(capture.Envelopes[1].Data, "Reason"));
        Assert.Equal(3, Read(capture.Envelopes[1].Data, "Quantity"));
    }

    [Fact]
    public async Task Identity_events_go_to_hakim_and_owner_with_ids_and_status_only()
    {
        var userId = Guid.NewGuid();
        var capture = new Capture();
        var service = capture.BuildService();

        await service.NotifyIdentitySubmittedAsync(userId, "Pending");
        await service.NotifyIdentityReviewedAsync(userId, "Verified", approved: true);

        Assert.Equal(2, capture.Envelopes.Count);
        Assert.Equal("IdentitySubmitted", capture.Envelopes[0].EventType);
        Assert.Contains("role:Hakim", capture.Groups[0]);
        Assert.Contains($"user:{userId}", capture.Groups[0]);
        Assert.Equal("Pending", Read(capture.Envelopes[0].Data, "Status"));
        Assert.Null(Read(capture.Envelopes[0].Data, "IdentityImageUrl"));
        Assert.Equal("IdentityReviewed", capture.Envelopes[1].EventType);
        Assert.Equal(true, Read(capture.Envelopes[1].Data, "Approved"));
    }

    [Fact]
    public async Task Admin_events_go_to_hakim_only_without_sensitive_payload()
    {
        var capture = new Capture();
        var service = capture.BuildService();

        await service.NotifyAppSettingChangedAsync("supportWhatsAppNumber");
        await service.NotifyErrorLogCreatedAsync("Exception", 500);

        Assert.Equal(2, capture.Envelopes.Count);
        Assert.All(capture.Groups, g => Assert.Equal(new[] { "role:Hakim" }, g));
        Assert.Equal("supportWhatsAppNumber", Read(capture.Envelopes[0].Data, "Key"));
        Assert.Null(Read(capture.Envelopes[0].Data, "Value"));
        Assert.Equal(500, Read(capture.Envelopes[1].Data, "StatusCode"));
        Assert.Null(Read(capture.Envelopes[1].Data, "Path"));
    }

    [Fact]
    public async Task Donation_tracking_group_gets_sanitized_verified_event()
    {
        var caseId = Guid.NewGuid();
        var donationId = Guid.NewGuid();
        var donorId = Guid.NewGuid();
        var capture = new Capture();
        var service = capture.BuildService();

        await service.NotifyDonationVerifiedAsync(
            caseId, donationId, 500, 500, donorId, "أحمد محمود", "حالة");

        Assert.Equal(2, capture.Envelopes.Count);
        Assert.Contains($"donation:{donationId}", capture.Groups[1]);
        Assert.Contains($"case:{caseId}", capture.Groups[1]);
        Assert.Null(Read(capture.Envelopes[1].Data, "DonorId"));
        Assert.Null(Read(capture.Envelopes[1].Data, "DonorName"));
    }

    [Fact]
    public async Task Case_published_goes_to_public_group_so_visitors_see_it()
    {
        var capture = new Capture();
        var service = capture.BuildService();

        await service.NotifyCasePublishedAsync(Guid.NewGuid(), "حالة جديدة");

        Assert.Single(capture.Envelopes);
        Assert.Equal(new[] { "public" }, capture.Groups[0]);
    }

    [Fact]
    public async Task Sanitized_case_updates_reach_public_case_group_without_donor_identity()
    {
        var caseId = Guid.NewGuid();
        var donationId = Guid.NewGuid();
        var donorId = Guid.NewGuid();
        var capture = new Capture();
        var service = capture.BuildService();

        await service.NotifyDonationVerifiedAsync(
            caseId, donationId, 500, 500, donorId, "أحمد محمود", "حالة");
        await service.NotifyCaseFulfilledAsync(caseId, DateTime.UtcNow, "حالة");

        // النسخة المنقّاة بس هي اللي توصل للزائر، من غير اسم أو معرّف متبرع
        Assert.Contains($"public-case:{caseId}", capture.Groups[1]);
        Assert.Null(Read(capture.Envelopes[1].Data, "DonorId"));
        Assert.Null(Read(capture.Envelopes[1].Data, "DonorName"));
        Assert.Contains("public", capture.Groups[2]);
        Assert.Contains($"public-case:{caseId}", capture.Groups[2]);
        // الأحداث الحساسة ما تروحش لأي مجموعة عامة
        Assert.All(capture.Groups.Take(1),
            g => Assert.DoesNotContain(g, x => x.StartsWith("public")));
    }

    // أحداث البيانات الحية المنقّاة لازم توصل لمجموعة public: اللي واقف
    // على الرئيسية أو قائمة الحالات مش منضم لمجموعة حالة بعينها، ومن
    // غير public أرقام الكروت ما بتتحدّثش لحظيًا عند حد.
    [Fact]
    public async Task A_pending_donation_reaches_the_public_group_without_donor_data()
    {
        var caseId = Guid.NewGuid();
        var capture = new Capture();
        var service = capture.BuildService();

        await service.NotifyDonationPendingCreatedAsync(
            Guid.NewGuid(), 500, caseId, Guid.NewGuid());

        Assert.Contains("public", capture.Groups[0]);
        Assert.Contains($"public-case:{caseId}", capture.Groups[0]);
        Assert.Null(Read(capture.Envelopes[0].Data, "DonorId"));
        Assert.Null(Read(capture.Envelopes[0].Data, "DonorName"));
    }

    [Fact]
    public async Task A_verified_donation_reaches_the_public_group_sanitized()
    {
        var caseId = Guid.NewGuid();
        var capture = new Capture();
        var service = capture.BuildService();

        await service.NotifyDonationVerifiedAsync(
            caseId, Guid.NewGuid(), 500, 1500, Guid.NewGuid(), "أحمد محمود", "حالة");

        // النسخة التانية هي المنقّاة، وهي اللي بتروح للعامة
        Assert.Contains("public", capture.Groups[1]);
        Assert.Null(Read(capture.Envelopes[1].Data, "DonorId"));
        Assert.Null(Read(capture.Envelopes[1].Data, "DonorName"));
        Assert.Equal(1500m, Read(capture.Envelopes[1].Data, "CollectedAmount"));
    }

    // انتقالات مراجعة طلب الدفع (تعليق/إيصال/تمديد/رجوع): إشارة
    // بمعرّفات بس للحكيم وصاحب الطلب ومتابع الكود، ومش لمجموعة
    // الحالة ولا العامة، ومن غير سبب أو مبلغ أو معرّف متبرع.
    [Fact]
    public async Task Donation_review_signals_go_to_hakim_donor_and_tracking_group_only()
    {
        var caseId = Guid.NewGuid();
        var donationId = Guid.NewGuid();
        var donorId = Guid.NewGuid();
        var capture = new Capture();
        var service = capture.BuildService();

        await service.NotifyDonationSuspendedAsync(caseId, donationId, donorId);
        await service.NotifyDonationReceiptUploadedAsync(caseId, donationId, donorId, resumedFromSuspension: true);
        await service.NotifyDonationDeadlineExtendedAsync(caseId, donationId, donorId, isSuspended: true);
        await service.NotifyDonationSuspensionReturnedAsync(caseId, donationId, donorId);

        Assert.Equal(
            new[]
            {
                "DonationSuspended", "DonationReceiptUploaded",
                "DonationDeadlineExtended", "DonationSuspensionReturned"
            },
            capture.Envelopes.Select(e => e.EventType).ToArray());
        Assert.All(capture.Groups, groups =>
        {
            Assert.Contains("role:Hakim", groups);
            Assert.Contains($"user:{donorId}", groups);
            Assert.Contains($"donation:{donationId}", groups);
            Assert.DoesNotContain(groups, g => g.StartsWith("public"));
            Assert.DoesNotContain($"case:{caseId}", groups);
        });
        Assert.All(capture.Envelopes, envelope =>
        {
            Assert.Equal(donationId, Read(envelope.Data, "DonationId"));
            Assert.Equal("Pending", Read(envelope.Data, "Status"));
            Assert.Null(Read(envelope.Data, "DonorId"));
            Assert.Null(Read(envelope.Data, "Reason"));
            Assert.Null(Read(envelope.Data, "Amount"));
        });
        Assert.Equal(true, Read(capture.Envelopes[0].Data, "IsSuspended"));
        Assert.Equal(false, Read(capture.Envelopes[1].Data, "IsSuspended"));
        Assert.Equal(true, Read(capture.Envelopes[1].Data, "ResumedFromSuspension"));
    }

    // تبرع ضيف معلّق: مفيش حساب يتبعت له، فالحكيم ومتابع الكود بس
    [Fact]
    public async Task A_suspended_guest_donation_signals_hakim_and_tracking_group_only()
    {
        var donationId = Guid.NewGuid();
        var capture = new Capture();
        var service = capture.BuildService();

        await service.NotifyDonationSuspendedAsync(Guid.NewGuid(), donationId, donorId: null);

        Assert.Single(capture.Envelopes);
        Assert.Equal(
            new[] { "role:Hakim", $"donation:{donationId}" },
            capture.Groups[0].ToArray());
    }

    [Fact]
    public async Task Pledge_proof_submitted_signals_hakim_donor_and_tracking_group_only()
    {
        var pledgeId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var donorId = Guid.NewGuid();
        var capture = new Capture();
        var service = capture.BuildService();

        await service.NotifyPledgeProofSubmittedAsync(pledgeId, itemId, donorId, "Verified");

        Assert.Single(capture.Envelopes);
        Assert.Equal("PledgeProofSubmitted", capture.Envelopes[0].EventType);
        Assert.Contains("role:Hakim", capture.Groups[0]);
        Assert.Contains($"user:{donorId}", capture.Groups[0]);
        Assert.Contains($"donation:{pledgeId}", capture.Groups[0]);
        Assert.Equal(pledgeId, Read(capture.Envelopes[0].Data, "PledgeId"));
        Assert.Null(Read(capture.Envelopes[0].Data, "DonorId"));
        Assert.Null(Read(capture.Envelopes[0].Data, "ProofPhotoUrl"));
    }

    [Fact]
    public async Task A_surplus_pending_donation_without_a_case_stays_off_public()
    {
        var capture = new Capture();
        var service = capture.BuildService();

        await service.NotifyDonationPendingCreatedAsync(
            Guid.NewGuid(), 500, null, Guid.NewGuid());

        Assert.DoesNotContain("public", capture.Groups[0]);
    }
}
