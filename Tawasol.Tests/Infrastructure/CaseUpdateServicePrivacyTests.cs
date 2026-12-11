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
}
