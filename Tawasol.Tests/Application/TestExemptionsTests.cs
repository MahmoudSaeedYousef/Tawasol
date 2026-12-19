using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Features.Admin.Commands.AddTestExemption;
using Tawasol.Application.Features.Admin.Commands.RemoveTestExemption;
using Tawasol.Application.Features.Admin.Commands.SetRateLimitSettings;
using Tawasol.Application.Features.Admin.Queries.GetRateLimitSettings;
using Tawasol.Application.Features.Admin.Queries.GetTestExemptions;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Application.Features.Donations.Commands.GuestDonate;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Infrastructure.Persistence;
using Tawasol.Infrastructure.Persistence.Repositories;
using Tawasol.Infrastructure.Services;
using Xunit;

namespace Tawasol.Tests.Application;

// استثناءات التجربة (جهاز/حساب معتمد من الحكيم) ومفتاح قواعد حد
// المحاولات المؤقت: المستثنى بيعدّي حدي الضيف، والعادي بيفضل
// محظور، والمفتاح المقفول بيوقف الحدود عن الكل مؤقتاً من غير ما
// يمس قواعد أمان الفلوس، وغير الحكيم ما يقدرش يدير أي حاجة من دي.
public class TestExemptionsTests
{
    private static readonly Guid HakimId = Guid.NewGuid();
    private const string DeviceId = "test-device-uuid-1234";

    private sealed class Harness : IDisposable
    {
        public ServiceProvider Provider { get; }
        public IServiceScope Scope { get; }
        public AppDbContext Db { get; }
        public IRateLimitGate Gate { get; }
        public User AccountUser { get; } = new("محمود للتجربة", "01012345678");
        public Mock<IUserRepository> Users { get; } = new();
        public Mock<ICaseUpdateService> Realtime { get; } = new();

        public AddTestExemptionCommandHandler Add { get; }
        public RemoveTestExemptionCommandHandler Remove { get; }
        public GetTestExemptionsQueryHandler List { get; }
        public GetRateLimitSettingsQueryHandler GetSettings { get; }
        public SetRateLimitSettingsCommandHandler SetSettings { get; }

        public Harness()
        {
            var dbName = Guid.NewGuid().ToString();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(dbName));
            services.AddScoped<ITestExemptionRepository, TestExemptionRepository>();
            services.AddScoped<ISettingsService, SettingsService>();
            services.AddSingleton<IRateLimitGate, RateLimitGate>();
            Provider = services.BuildServiceProvider();
            Scope = Provider.CreateScope();
            Db = Scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Db.Database.EnsureCreated();
            Gate = Provider.GetRequiredService<IRateLimitGate>();

            Users.Setup(r => r.GetByIdAsync(AccountUser.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(AccountUser);
            Users.Setup(r => r.GetByPhoneAsync("01012345678", It.IsAny<CancellationToken>()))
                .ReturnsAsync(AccountUser);
            Users.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<User> { AccountUser });

            var exemptions = Scope.ServiceProvider.GetRequiredService<ITestExemptionRepository>();
            var settings = Scope.ServiceProvider.GetRequiredService<ISettingsService>();
            var unitOfWork = new UnitOfWork(Db);

            Add = new AddTestExemptionCommandHandler(
                exemptions, Users.Object, unitOfWork, Gate,
                NullLogger<AddTestExemptionCommandHandler>.Instance);
            Remove = new RemoveTestExemptionCommandHandler(
                exemptions, unitOfWork, Gate,
                NullLogger<RemoveTestExemptionCommandHandler>.Instance);
            List = new GetTestExemptionsQueryHandler(exemptions, Users.Object);
            GetSettings = new GetRateLimitSettingsQueryHandler(settings);
            SetSettings = new SetRateLimitSettingsCommandHandler(
                settings, Gate, Realtime.Object,
                NullLogger<SetRateLimitSettingsCommandHandler>.Instance);
        }

        public async Task AddDeviceAsync(string deviceId = DeviceId)
        {
            var result = await Add.Handle(new AddTestExemptionCommand(
                "device", deviceId, null, "جهازي", HakimId, IsHakim: true), CancellationToken.None);
            Assert.True(result.IsSuccess);
        }

        public async Task AddAccountAsync()
        {
            var result = await Add.Handle(new AddTestExemptionCommand(
                "account", null, "+201012345678", null, HakimId, IsHakim: true), CancellationToken.None);
            Assert.True(result.IsSuccess);
        }

        public async Task SetRateLimitsAsync(bool enabled)
        {
            var result = await SetSettings.Handle(
                new SetRateLimitSettingsCommand(enabled, HakimId, IsHakim: true),
                CancellationToken.None);
            Assert.True(result.IsSuccess);
        }

        public void Dispose()
        {
            Scope.Dispose();
            Provider.Dispose();
        }
    }

    // تبرع ضيف وصل للسقف اليومي أصلاً (١٠ سجلات في ٢٤ ساعة)
    private static GuestDonateCommandHandler GuestHandlerAtDailyCap(
        Harness h, Case? existingCase = null, Guid? authenticatedUserId = null)
    {
        var channel = new TransferMethod(TransferMethodKinds.VodafoneCash, "01000000000", "قناة", 1);
        var channels = new Mock<ITransferMethodRepository>();
        channels.Setup(r => r.GetByIdAsync(channel.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(channel);

        var donations = new Mock<IDonationRepository>();
        donations.Setup(r => r.CountGuestDonationsAsync(
                It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DonationOptions().GuestDailyCap);
        donations.Setup(r => r.SumPendingByCaseAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0m);
        donations.Setup(r => r.ReferenceCodeExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        donations.Setup(r => r.AddAsync(It.IsAny<Donation>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.GetByIdForUpdateAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingCase);

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var updates = new Mock<ICaseUpdateService>();
        updates.Setup(s => s.NotifyDonationPendingCreatedAsync(
                It.IsAny<Guid>(), It.IsAny<decimal>(), It.IsAny<Guid?>(), It.IsAny<Guid?>()))
            .Returns(Task.CompletedTask);

        IHttpContextAccessor? accessor = null;
        if (authenticatedUserId.HasValue)
        {
            var http = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(ClaimTypes.NameIdentifier, authenticatedUserId.Value.ToString())],
                    "test"))
            };
            accessor = new HttpContextAccessor { HttpContext = http };
        }

        var handler = new GuestDonateCommandHandler(
            cases.Object, donations.Object, new Mock<IFileService>().Object,
            unitOfWork.Object, updates.Object, Options.Create(new DonationOptions { RequireReceiptForCaseDonation = false }),
            httpContextAccessor: accessor,
            transferMethodRepository: channels.Object,
            rateLimitGate: h.Gate);

        // قناة الدفع لازم تيجي مع كل طلب تجربة
        GuestChannelId = channel.Id;
        return handler;
    }

    private static Guid GuestChannelId;

    private static GuestDonateCommand GuestCommand(string deviceId = DeviceId, Guid caseId = default, decimal amount = 500m) =>
        new(caseId, amount, "fingerprint", TransferMethodId: GuestChannelId,
            GuestDeviceHash: GuestFingerprint.ComputeDevice(deviceId));

    [Fact]
    public async Task Adding_a_device_stores_only_the_hash_and_lists_a_masked_preview()
    {
        using var h = new Harness();
        await h.AddDeviceAsync();

        var stored = await h.Db.TestExemptions.SingleAsync();
        Assert.Equal(GuestFingerprint.ComputeDevice(DeviceId), stored.DeviceFingerprintHash);
        Assert.NotEqual(DeviceId, stored.DeviceFingerprintHash);

        var list = await h.List.Handle(new GetTestExemptionsQuery(IsHakim: true), CancellationToken.None);
        Assert.True(list.IsSuccess);
        var item = Assert.Single(list.Data!);
        Assert.Equal("device", item.Type);
        Assert.Equal("جهازي", item.Label);
        Assert.Equal(8, item.Preview.Length);
        Assert.Equal(stored.DeviceFingerprintHash![..8], item.Preview);
    }

    [Fact]
    public async Task Adding_an_account_by_phone_resolves_the_user_and_masks_the_number()
    {
        using var h = new Harness();
        await h.AddAccountAsync();

        var stored = await h.Db.TestExemptions.SingleAsync();
        Assert.Equal(h.AccountUser.Id, stored.UserId);
        Assert.Null(stored.DeviceFingerprintHash);

        var list = await h.List.Handle(new GetTestExemptionsQuery(IsHakim: true), CancellationToken.None);
        var item = Assert.Single(list.Data!);
        Assert.Equal("account", item.Type);
        Assert.Equal("010••••••78", item.Preview);
        Assert.DoesNotContain("12345", item.Preview);
    }

    [Fact]
    public async Task Adding_an_unknown_account_is_refused()
    {
        using var h = new Harness();
        var result = await h.Add.Handle(new AddTestExemptionCommand(
            "account", null, "01099999999", null, HakimId, IsHakim: true), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(AddTestExemptionCommandHandler.AccountNotFound, result.Errors!);
        Assert.Empty(await h.Db.TestExemptions.ToListAsync());
    }

    [Fact]
    public async Task A_non_hakim_cannot_add_remove_or_change_the_switch()
    {
        using var h = new Harness();
        await h.AddDeviceAsync();
        var stored = await h.Db.TestExemptions.SingleAsync();

        var add = await h.Add.Handle(new AddTestExemptionCommand(
            "device", "another-device", null, null, Guid.NewGuid(), IsHakim: false),
            CancellationToken.None);
        var remove = await h.Remove.Handle(
            new RemoveTestExemptionCommand(stored.Id, Guid.NewGuid(), IsHakim: false),
            CancellationToken.None);
        var set = await h.SetSettings.Handle(
            new SetRateLimitSettingsCommand(false, Guid.NewGuid(), IsHakim: false),
            CancellationToken.None);
        var list = await h.List.Handle(new GetTestExemptionsQuery(IsHakim: false), CancellationToken.None);

        Assert.False(add.IsSuccess);
        Assert.False(remove.IsSuccess);
        Assert.False(set.IsSuccess);
        Assert.False(list.IsSuccess);
        Assert.Single(await h.Db.TestExemptions.ToListAsync());
        Assert.True(h.Gate.IsEnabled);
    }

    [Fact]
    public async Task An_exempt_device_passes_the_daily_cap_and_a_normal_device_stays_blocked()
    {
        using var h = new Harness();
        await h.AddDeviceAsync();
        var handler = GuestHandlerAtDailyCap(h);

        var exempt = await handler.Handle(GuestCommand(), CancellationToken.None);
        Assert.True(exempt.IsSuccess);

        var normal = await handler.Handle(GuestCommand("someone-elses-device"), CancellationToken.None);
        Assert.False(normal.IsSuccess);
        Assert.Contains(GuestDonateCommandHandler.TooMany, normal.Errors!);
    }

    [Fact]
    public async Task An_exempt_account_passes_the_daily_cap_even_on_an_unknown_device()
    {
        using var h = new Harness();
        await h.AddAccountAsync();
        var handler = GuestHandlerAtDailyCap(h, authenticatedUserId: h.AccountUser.Id);

        var result = await handler.Handle(GuestCommand("unknown-device"), CancellationToken.None);
        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Removing_an_exemption_brings_the_cap_back()
    {
        using var h = new Harness();
        await h.AddDeviceAsync();
        var stored = await h.Db.TestExemptions.SingleAsync();

        var removed = await h.Remove.Handle(
            new RemoveTestExemptionCommand(stored.Id, HakimId, IsHakim: true),
            CancellationToken.None);
        Assert.True(removed.IsSuccess);
        Assert.False(h.Gate.IsExemptDeviceHash(GuestFingerprint.ComputeDevice(DeviceId)));

        var handler = GuestHandlerAtDailyCap(h);
        var result = await handler.Handle(GuestCommand(), CancellationToken.None);
        Assert.False(result.IsSuccess);
        Assert.Contains(GuestDonateCommandHandler.TooMany, result.Errors!);
    }

    [Fact]
    public async Task The_switch_defaults_on_and_turning_it_off_lifts_the_cap_for_everyone()
    {
        using var h = new Harness();

        var initial = await h.GetSettings.Handle(
            new GetRateLimitSettingsQuery(IsHakim: true), CancellationToken.None);
        Assert.True(initial.Data!.Enabled);

        await h.SetRateLimitsAsync(enabled: false);
        Assert.False(h.Gate.IsEnabled);

        // الصف متسجل بمين عدّل، والوصف بيقول إنه مؤقت
        var row = await h.Db.AppSettings.SingleAsync(s => s.Key == AppSettingKeys.RateLimitingEnabled);
        Assert.Equal("false", row.Value);
        Assert.Equal(HakimId, row.UpdatedBy);
        Assert.Contains("مؤقت", row.Description!);

        var handler = GuestHandlerAtDailyCap(h);
        var whileOff = await handler.Handle(GuestCommand("any-device"), CancellationToken.None);
        Assert.True(whileOff.IsSuccess);

        // تشغيل المفتاح بيرجّع الحظر على العادي، والمستثنى يفضل يعدّي
        await h.AddDeviceAsync();
        await h.SetRateLimitsAsync(enabled: true);
        Assert.True(h.Gate.IsEnabled);

        var normalAfterOn = await handler.Handle(GuestCommand("any-device"), CancellationToken.None);
        Assert.False(normalAfterOn.IsSuccess);
        Assert.Contains(GuestDonateCommandHandler.TooMany, normalAfterOn.Errors!);

        var exemptAfterOn = await handler.Handle(GuestCommand(), CancellationToken.None);
        Assert.True(exemptAfterOn.IsSuccess);
    }

    [Fact]
    public async Task Money_safety_rules_still_apply_while_the_switch_is_off()
    {
        using var h = new Harness();
        await h.SetRateLimitsAsync(enabled: false);

        // حالة متبقيها ١٠٠٠ والمبلغ ٥٠٠٠: حتى والمفتاح مقفول
        // المبلغ ما بيتحجزش على الحالة، بيبقى فائض محتاج اختيار
        var @case = new Case("عملية", "وصف", null, 1_000m, CaseItemType.Monetary, Guid.NewGuid());
        @case.TransitionTo(CaseStatus.Researched);
        @case.TransitionTo(CaseStatus.Published);
        var handler = GuestHandlerAtDailyCap(h, existingCase: @case);

        var result = await handler.Handle(
            GuestCommand(caseId: @case.Id, amount: 5_000m), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(result.Data!.IsSurplus);
        Assert.Equal(0m, @case.PledgedAmount);
    }

    [Fact]
    public async Task The_gate_defaults_to_enabled_with_no_exemptions_before_any_row_exists()
    {
        using var h = new Harness();
        await h.Gate.RefreshAsync();

        Assert.True(h.Gate.IsEnabled);
        Assert.False(h.Gate.ShouldBypassDonationLimits(
            GuestFingerprint.ComputeDevice(DeviceId), h.AccountUser.Id));
    }
}
