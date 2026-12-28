using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Tawasol.Application.Features.CaseReports;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Infrastructure.Persistence;
using Tawasol.Infrastructure.Persistence.Repositories;
using Tawasol.Infrastructure.Services;
using Xunit;

namespace Tawasol.Tests.Application;

// بلاغات «بلّغ عن حالة» (قرار محمود 2026-12-28): إرسال خفيف من
// غير حساب، موافقة إلزامية، حدود الرقم والعنوان، مفتاح قفل عند
// الحكيم، وإدارة للحكيم بس مع تنبيه تكرار الرقم وعدّاد الجديد.
// الاختبارات على قاعدة InMemory بالـrepository والخدمات الحقيقية.
public class CaseReportTests
{
    private static readonly DateTime Now = new(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);
    private const string Phone = "01012345678";
    private const string OtherPhone = "01112345678";
    private const string IpHash = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

    private sealed class Harness : IDisposable
    {
        public AppDbContext Context { get; }
        public SubmitCaseReportCommandHandler Submit { get; }
        public CaseReportAdminHandlers Admin { get; }

        public Harness()
        {
            Context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase($"tawasol-case-reports-{Guid.NewGuid()}")
                .Options);
            var reports = new CaseReportRepository(Context);
            var settings = new SettingsService(Context);
            var unitOfWork = new UnitOfWork(Context);
            var time = new FixedTimeProvider(Now);
            Submit = new SubmitCaseReportCommandHandler(reports, settings, unitOfWork, time);
            Admin = new CaseReportAdminHandlers(
                reports, settings, unitOfWork,
                NullLogger<CaseReportAdminHandlers>.Instance, time);
        }

        public async Task<CaseReport> SeedAsync(
            string phone = Phone,
            DateTime? createdAt = null,
            CaseReportStatus status = CaseReportStatus.New,
            string? ipHash = null,
            string familyName = "أسرة تجريبية")
        {
            var report = new CaseReport(
                familyName, phone, "زاوية البقلي", "محتاجين مساعدة في العلاج",
                familyConsent: true, ipHash, createdAt ?? Now.AddHours(-1));
            if (status != CaseReportStatus.New)
                report.ChangeStatus(status, Now);
            Context.CaseReports.Add(report);
            await Context.SaveChangesAsync();
            Context.ChangeTracker.Clear();
            return report;
        }

        public void Dispose() => Context.Dispose();
    }

    private sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() =>
            new(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc));
    }

    private static SubmitCaseReportCommand ValidCommand(
        string phone = Phone, bool consent = true, string? ipHash = IpHash) =>
        new("أسرة تجريبية", phone, "زاوية البقلي", "محتاجين مساعدة في العلاج",
            consent, ipHash);

    [Fact]
    public async Task Submit_valid_report_is_received_and_stored_normalized()
    {
        using var h = new Harness();

        // الرقم بالصيغة الدولية بيتخزن بصيغته الموحدة زي باقي المشروع
        var result = await h.Submit.Handle(ValidCommand(phone: "+201012345678"), default);

        Assert.True(result.IsSuccess);
        Assert.True(result.Data!.Received);
        var stored = await h.Context.CaseReports.SingleAsync();
        Assert.Equal(Phone, stored.ContactPhone);
        Assert.Equal(CaseReportStatus.New, stored.Status);
        Assert.True(stored.FamilyConsent);
        Assert.Equal(Now, stored.CreatedAt);
        Assert.Equal(IpHash, stored.IpHash);
    }

    [Fact]
    public async Task Submit_without_family_consent_is_rejected()
    {
        using var h = new Harness();

        var result = await h.Submit.Handle(ValidCommand(consent: false), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(SubmitCaseReportCommandHandler.ConsentRequired, result.Code);
        Assert.Empty(await h.Context.CaseReports.ToListAsync());

        // والـvalidator بيوقفه قبل الـhandler برسالة عربية
        var validation = new SubmitCaseReportCommandValidator()
            .Validate(ValidCommand(consent: false));
        Assert.False(validation.IsValid);
        Assert.Contains(validation.Errors,
            e => e.ErrorMessage.Contains("موافقة"));
    }

    [Fact]
    public void Validator_rejects_invalid_phone_and_overlong_fields()
    {
        var validator = new SubmitCaseReportCommandValidator();

        Assert.False(validator.Validate(ValidCommand(phone: "12345")).IsValid);
        Assert.False(validator.Validate(ValidCommand(phone: "01312345678")).IsValid);
        Assert.False(validator.Validate(
            ValidCommand() with { NeedSummary = new string('ا', 1001) }).IsValid);
        Assert.False(validator.Validate(
            ValidCommand() with { FamilyName = " " }).IsValid);
        Assert.True(validator.Validate(ValidCommand()).IsValid);
    }

    [Fact]
    public async Task Submit_when_hakim_closed_intake_is_rejected_until_reopened()
    {
        using var h = new Harness();
        var hakimId = Guid.NewGuid();

        // الافتراضي الاستقبال شغال
        var settings = await h.Admin.Handle(new GetCaseReportsSettingsQuery(IsHakim: true), default);
        Assert.True(settings.Data!.CaseReportsEnabled);

        await h.Admin.Handle(new SetCaseReportsEnabledCommand(false, hakimId, IsHakim: true), default);
        var closed = await h.Submit.Handle(ValidCommand(), default);
        Assert.False(closed.IsSuccess);
        Assert.Equal(SubmitCaseReportCommandHandler.Disabled, closed.Code);
        Assert.Empty(await h.Context.CaseReports.ToListAsync());

        await h.Admin.Handle(new SetCaseReportsEnabledCommand(true, hakimId, IsHakim: true), default);
        var reopened = await h.Submit.Handle(ValidCommand(), default);
        Assert.True(reopened.IsSuccess);
    }

    [Fact]
    public async Task Submit_same_contact_phone_is_capped_at_three_in_30_days()
    {
        using var h = new Harness();
        for (var i = 0; i < 3; i++)
            await h.SeedAsync(createdAt: Now.AddDays(-i - 1), ipHash: $"hash-{i}");

        var result = await h.Submit.Handle(ValidCommand(), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(SubmitCaseReportCommandHandler.LimitReached, result.Code);
        Assert.Equal(3, await h.Context.CaseReports.CountAsync());
    }

    [Fact]
    public async Task Submit_reports_older_than_30_days_do_not_count_toward_phone_limit()
    {
        using var h = new Harness();
        for (var i = 0; i < 3; i++)
            await h.SeedAsync(createdAt: Now.AddDays(-31 - i), ipHash: $"hash-{i}");

        var result = await h.Submit.Handle(ValidCommand(), default);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Submit_same_ip_hash_is_capped_at_five_in_a_day()
    {
        using var h = new Harness();
        var phones = new[]
        {
            "01011111111", "01111111111", "01211111111", "01511111111", "01022222222"
        };
        foreach (var phone in phones)
            await h.SeedAsync(phone: phone, createdAt: Now.AddHours(-2), ipHash: IpHash);

        var result = await h.Submit.Handle(ValidCommand(phone: OtherPhone), default);

        Assert.False(result.IsSuccess);
        Assert.Equal(SubmitCaseReportCommandHandler.LimitReached, result.Code);
    }

    [Fact]
    public async Task Hakim_list_is_newest_first_with_duplicate_flag_and_status_filter()
    {
        using var h = new Harness();
        var older = await h.SeedAsync(
            createdAt: Now.AddDays(-10), status: CaseReportStatus.Done);
        var newer = await h.SeedAsync(createdAt: Now.AddDays(-1));
        var other = await h.SeedAsync(phone: OtherPhone, createdAt: Now.AddHours(-1));

        var all = await h.Admin.Handle(new GetCaseReportsQuery(null, IsHakim: true), default);

        Assert.True(all.IsSuccess);
        Assert.Equal(
            new[] { other.Id, newer.Id, older.Id },
            all.Data!.Select(r => r.Id).ToArray());
        // الرقم اتبلغ عنه قبل كده: الأحدث منبّه، والأقدم لأ،
        // ورقم تاني خالص لأ
        Assert.False(all.Data[0].IsPossibleDuplicate);
        Assert.True(all.Data[1].IsPossibleDuplicate);
        Assert.False(all.Data[2].IsPossibleDuplicate);
        Assert.Equal("New", all.Data[1].Status);
        Assert.Equal(Phone, all.Data[1].ContactPhone);

        // الفلترة بالحالة: التنبيه يفضل ظاهر حتى لو البلاغ
        // الأقدم «خلص» ومش في القايمة المفلترة
        var fresh = await h.Admin.Handle(new GetCaseReportsQuery("New", IsHakim: true), default);
        Assert.Equal(2, fresh.Data!.Count);
        Assert.True(fresh.Data.Single(r => r.Id == newer.Id).IsPossibleDuplicate);

        var invalid = await h.Admin.Handle(new GetCaseReportsQuery("Pending", IsHakim: true), default);
        Assert.False(invalid.IsSuccess);
        Assert.Equal(CaseReportAdminHandlers.InvalidStatus, invalid.Code);
    }

    [Fact]
    public async Task Hakim_changes_status_and_new_count_follows()
    {
        using var h = new Harness();
        var report = await h.SeedAsync();
        await h.SeedAsync(phone: OtherPhone);

        var before = await h.Admin.Handle(new GetCaseReportNewCountQuery(IsHakim: true), default);
        Assert.Equal(2, before.Data!.Count);

        var contacted = await h.Admin.Handle(
            new UpdateCaseReportStatusCommand(report.Id, "Contacted", IsHakim: true), default);
        Assert.True(contacted.IsSuccess);
        Assert.Equal("Contacted", contacted.Data!.Status);

        var done = await h.Admin.Handle(
            new UpdateCaseReportStatusCommand(report.Id, "done", IsHakim: true), default);
        Assert.True(done.IsSuccess);
        Assert.Equal("Done", done.Data!.Status);

        var after = await h.Admin.Handle(new GetCaseReportNewCountQuery(IsHakim: true), default);
        Assert.Equal(1, after.Data!.Count);

        var invalid = await h.Admin.Handle(
            new UpdateCaseReportStatusCommand(report.Id, "Closed", IsHakim: true), default);
        Assert.False(invalid.IsSuccess);
        Assert.Equal(CaseReportAdminHandlers.InvalidStatus, invalid.Code);

        var missing = await h.Admin.Handle(
            new UpdateCaseReportStatusCommand(Guid.NewGuid(), "Done", IsHakim: true), default);
        Assert.False(missing.IsSuccess);
        Assert.Equal(CaseReportAdminHandlers.NotFound, missing.Code);
    }

    [Fact]
    public async Task Non_hakim_cannot_list_count_change_status_or_toggle_intake()
    {
        using var h = new Harness();
        var report = await h.SeedAsync();

        var results = new[]
        {
            (await h.Admin.Handle(new GetCaseReportsQuery(null, IsHakim: false), default)).IsSuccess,
            (await h.Admin.Handle(new GetCaseReportNewCountQuery(IsHakim: false), default)).IsSuccess,
            (await h.Admin.Handle(
                new UpdateCaseReportStatusCommand(report.Id, "Done", IsHakim: false), default)).IsSuccess,
            (await h.Admin.Handle(new GetCaseReportsSettingsQuery(IsHakim: false), default)).IsSuccess,
            (await h.Admin.Handle(
                new SetCaseReportsEnabledCommand(false, Guid.NewGuid(), IsHakim: false), default)).IsSuccess
        };

        Assert.All(results, r => Assert.False(r));
        // ومفيش حاجة اتغيرت من المحاولات دي
        var stored = await h.Context.CaseReports.SingleAsync();
        Assert.Equal(CaseReportStatus.New, stored.Status);
        var settings = await h.Admin.Handle(new GetCaseReportsSettingsQuery(IsHakim: true), default);
        Assert.True(settings.Data!.CaseReportsEnabled);
    }
}
