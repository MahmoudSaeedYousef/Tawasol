using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Features.Feedback.Admin;
using Tawasol.Application.Features.Feedback.SubmitFeedback;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Infrastructure.Persistence;
using Tawasol.Infrastructure.Persistence.Repositories;
using Tawasol.Infrastructure.Services;
using Xunit;

namespace Tawasol.Tests.Application;

// «شكوى أو اقتراح» (قرار محمود 2026-12-28): استقبال بس للإدارة.
// الزائر والمستخدم يبعتوا والرقم اختياري والمجهول مسموح، والقائمة
// والعدّاد وتغيير الحالة للحكيم بس، ومفيش كود متابعة للرسالة ولا
// رد من جوه التطبيق. حدود الإزعاج: 5/يوم لنفس العنوان و5/30 يوم
// لنفس الرقم، ومفتاح الحكيم بيقفل الاستقبال كله.
public class FeedbackMessagesTests
{
    private static readonly Guid HakimId = Guid.NewGuid();

    private sealed class Harness : IDisposable
    {
        public ServiceProvider Provider { get; }
        public IServiceScope Scope { get; }
        public AppDbContext Db { get; }
        public ISettingsService Settings { get; }
        public SubmitFeedbackCommandHandler Submit { get; }
        public AdminFeedbackHandler Admin { get; }

        public Harness()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDbContext<AppDbContext>(
                o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
            Provider = services.BuildServiceProvider();
            Scope = Provider.CreateScope();
            Db = Scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Db.Database.EnsureCreated();

            var repository = new FeedbackMessageRepository(Db);
            Settings = new SettingsService(Db);
            var gate = new Mock<IRateLimitGate>();
            gate.Setup(g => g.IsEnabled).Returns(true);

            Submit = new SubmitFeedbackCommandHandler(
                repository, Settings, new UnitOfWork(Db), gate.Object);
            Admin = new AdminFeedbackHandler(repository, new UnitOfWork(Db));
        }

        public async Task SeedAsync(
            FeedbackMessageType type = FeedbackMessageType.Other,
            string? contactPhone = null,
            string? ipHash = null,
            DateTime? createdAtUtc = null)
        {
            Db.FeedbackMessages.Add(new FeedbackMessage(
                type, "رسالة مزروعة للاختبار", contactPhone, null, ipHash,
                createdAtUtc ?? DateTime.UtcNow));
            await Db.SaveChangesAsync();
        }

        public void Dispose()
        {
            Scope.Dispose();
            Provider.Dispose();
        }
    }

    private static SubmitFeedbackCommand Anonymous(
        string type = "Suggestion", string message = "اقتراح لتحسين التطبيق",
        string? phone = null, string? code = null, string ip = "203.0.113.10") =>
        new(type, message, phone, code, ip);

    [Fact]
    public async Task Anonymous_message_is_received_without_phone_or_code()
    {
        using var h = new Harness();

        var result = await h.Submit.Handle(Anonymous(), default);

        Assert.True(result.IsSuccess);
        var stored = await h.Db.FeedbackMessages.SingleAsync();
        Assert.Equal(FeedbackMessageType.Suggestion, stored.Type);
        Assert.Equal(FeedbackMessageStatus.New, stored.Status);
        Assert.Null(stored.ContactPhone);
        Assert.Null(stored.DonationTrackingCode);
        // العنوان بيتخزن هاشه بس، مش الخام
        Assert.Equal(GuestFingerprint.Compute("203.0.113.10", null), stored.IpHash);
        Assert.NotEqual("203.0.113.10", stored.IpHash);
    }

    [Fact]
    public async Task Phone_is_normalized_and_tracking_code_stored_as_written()
    {
        using var h = new Harness();

        var result = await h.Submit.Handle(Anonymous(
            type: "DonationProblem", message: "التحويل ما ظهرش",
            phone: "+20 101 234 5678", code: "  ABC-123  "), default);

        Assert.True(result.IsSuccess);
        var stored = await h.Db.FeedbackMessages.SingleAsync();
        Assert.Equal("01012345678", stored.ContactPhone);
        Assert.Equal("ABC-123", stored.DonationTrackingCode);
    }

    [Theory]
    [InlineData("Unknown", "رسالة", null)]
    [InlineData("1", "رسالة", null)]
    [InlineData(null, "رسالة", null)]
    [InlineData("Other", "", null)]
    [InlineData("Other", "   ", null)]
    [InlineData("Other", null, null)]
    [InlineData("Other", "رسالة", "12345")]
    [InlineData("Other", "رسالة", "مش رقم")]
    public async Task Invalid_type_empty_message_or_bad_phone_is_rejected(
        string? type, string? message, string? phone)
    {
        using var h = new Harness();

        var result = await h.Submit.Handle(
            new SubmitFeedbackCommand(type, message, phone, null, "203.0.113.10"),
            default);

        Assert.False(result.IsSuccess);
        Assert.Empty(await h.Db.FeedbackMessages.ToListAsync());
    }

    [Fact]
    public async Task Too_long_message_is_rejected()
    {
        using var h = new Harness();

        var result = await h.Submit.Handle(
            Anonymous(message: new string('ا', FeedbackMessage.MaxMessageLength + 1)),
            default);

        Assert.False(result.IsSuccess);
        Assert.Equal(SubmitFeedbackCommandHandler.MessageTooLong, result.Errors!.Single());
    }

    [Fact]
    public async Task Disabled_intake_rejects_submission()
    {
        using var h = new Harness();
        await h.Settings.SetAsync(
            AppSettingKeys.FeedbackEnabled, false, HakimId, default,
            AppSettingKeys.FeedbackEnabledDescription);

        var result = await h.Submit.Handle(Anonymous(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(SubmitFeedbackCommandHandler.Disabled, result.Errors!.Single());
        Assert.Empty(await h.Db.FeedbackMessages.ToListAsync());
    }

    [Fact]
    public async Task Sixth_message_from_same_ip_in_a_day_is_rate_limited()
    {
        using var h = new Harness();

        for (var i = 0; i < 5; i++)
        {
            var ok = await h.Submit.Handle(
                Anonymous(message: $"رسالة رقم {i}"), default);
            Assert.True(ok.IsSuccess);
        }

        var sixth = await h.Submit.Handle(Anonymous(message: "رسالة زيادة"), default);

        Assert.False(sixth.IsSuccess);
        Assert.Equal(SubmitFeedbackCommandHandler.RateLimited, sixth.Errors!.Single());
        Assert.True(sixth.RetryAfterSeconds is > 0);

        // عنوان تاني مش متأثر بحد العنوان الأول
        var otherIp = await h.Submit.Handle(
            Anonymous(message: "من مكان تاني", ip: "203.0.113.99"), default);
        Assert.True(otherIp.IsSuccess);
    }

    [Fact]
    public async Task Sixth_message_from_same_phone_in_30_days_is_rate_limited()
    {
        using var h = new Harness();
        for (var i = 0; i < 5; i++)
            await h.SeedAsync(contactPhone: "01012345678", ipHash: $"hash-{i}");

        var result = await h.Submit.Handle(Anonymous(
            phone: "01012345678", ip: "203.0.113.55"), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(SubmitFeedbackCommandHandler.RateLimited, result.Errors!.Single());
        Assert.True(result.RetryAfterSeconds is > 0);
    }

    [Fact]
    public async Task Admin_list_count_and_status_are_hakim_only()
    {
        using var h = new Harness();
        await h.SeedAsync();
        var stored = await h.Db.FeedbackMessages.SingleAsync();

        var list = await h.Admin.Handle(
            new GetAdminFeedbackQuery(null, null, IsHakim: false), default);
        var count = await h.Admin.Handle(
            new GetFeedbackNewCountQuery(IsHakim: false), default);
        var update = await h.Admin.Handle(
            new UpdateFeedbackStatusCommand(stored.Id, "Seen", HakimId, IsHakim: false),
            default);

        Assert.False(list.IsSuccess);
        Assert.False(count.IsSuccess);
        Assert.False(update.IsSuccess);
        Assert.Equal(AdminFeedbackHandler.Forbidden, list.Errors!.Single());
    }

    [Fact]
    public async Task Hakim_list_is_newest_first_and_filters_by_status_and_type()
    {
        using var h = new Harness();
        var now = DateTime.UtcNow;
        await h.SeedAsync(FeedbackMessageType.Suggestion, createdAtUtc: now.AddHours(-2));
        await h.SeedAsync(FeedbackMessageType.CaseNote, createdAtUtc: now.AddHours(-1));
        await h.SeedAsync(FeedbackMessageType.Suggestion, createdAtUtc: now);

        var all = await h.Admin.Handle(
            new GetAdminFeedbackQuery(null, null, IsHakim: true), default);
        Assert.True(all.IsSuccess);
        Assert.Equal(3, all.Data!.Count);
        Assert.True(all.Data[0].CreatedAt > all.Data[1].CreatedAt);
        Assert.True(all.Data[1].CreatedAt > all.Data[2].CreatedAt);
        Assert.All(all.Data, m => Assert.Equal("New", m.Status));

        var suggestions = await h.Admin.Handle(
            new GetAdminFeedbackQuery("New", "Suggestion", IsHakim: true), default);
        Assert.True(suggestions.IsSuccess);
        Assert.Equal(2, suggestions.Data!.Count);
        Assert.All(suggestions.Data, m => Assert.Equal("Suggestion", m.Type));

        var invalid = await h.Admin.Handle(
            new GetAdminFeedbackQuery("Whatever", null, IsHakim: true), default);
        Assert.False(invalid.IsSuccess);
    }

    [Fact]
    public async Task Hakim_changes_status_and_new_count_follows()
    {
        using var h = new Harness();
        await h.SeedAsync();
        await h.SeedAsync();
        var stored = await h.Db.FeedbackMessages.FirstAsync();

        var before = await h.Admin.Handle(
            new GetFeedbackNewCountQuery(IsHakim: true), default);
        Assert.Equal(2, before.Data);

        var seen = await h.Admin.Handle(
            new UpdateFeedbackStatusCommand(stored.Id, "Seen", HakimId, IsHakim: true),
            default);
        Assert.True(seen.IsSuccess);
        Assert.Equal("Seen", seen.Data!.Status);
        Assert.Equal(HakimId, seen.Data.StatusUpdatedByUserId);
        Assert.NotNull(seen.Data.StatusUpdatedAt);

        var done = await h.Admin.Handle(
            new UpdateFeedbackStatusCommand(stored.Id, "Done", HakimId, IsHakim: true),
            default);
        Assert.True(done.IsSuccess);
        Assert.Equal("Done", done.Data!.Status);

        var after = await h.Admin.Handle(
            new GetFeedbackNewCountQuery(IsHakim: true), default);
        Assert.Equal(1, after.Data);

        var invalidStatus = await h.Admin.Handle(
            new UpdateFeedbackStatusCommand(stored.Id, "Closed", HakimId, IsHakim: true),
            default);
        Assert.False(invalidStatus.IsSuccess);

        var missing = await h.Admin.Handle(
            new UpdateFeedbackStatusCommand(Guid.NewGuid(), "Seen", HakimId, IsHakim: true),
            default);
        Assert.False(missing.IsSuccess);
        Assert.Equal(AdminFeedbackHandler.NotFound, missing.Errors!.Single());
    }
}
