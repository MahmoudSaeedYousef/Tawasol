using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Features.Admin.Commands.UpdateAppSetting;
using Tawasol.Application.Features.Settings.Queries.GetPublicSettings;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Xunit;

namespace Tawasol.Tests.Application;

public class PublicAppSettingsTests
{
    [Theory]
    [InlineData(AppSettingKeys.DeliveryLocationVerificationEnabled, "false", null)]
    [InlineData(AppSettingKeys.SupportWhatsAppDisplay, "01000000000", null)]
    [InlineData(AppSettingKeys.SupportWhatsAppNumber, "+201000000000", "01000000000")]
    [InlineData(AppSettingKeys.SupportWhatsAppNumber, "201000000000", "01011111111")]
    [InlineData(AppSettingKeys.SupportWhatsAppNumber, "201000000000", null)]
    public async Task Rejects_out_of_scope_keys_and_mismatched_phone_pairs(
        string key, string value, string? display)
    {
        var settings = new Mock<ISettingsService>(MockBehavior.Strict);
        var handler = new UpdateAppSettingCommandHandler(settings.Object, Mock.Of<ICaseUpdateService>(),
            NullLogger<UpdateAppSettingCommandHandler>.Instance);
        var result = await handler.Handle(new(key, value, display, Guid.NewGuid()), default);
        Assert.False(result.IsSuccess);
    }

    // الافتراضي قبل الإطلاق رقم تجريبي واضح، مش رقم شخصي
    [Fact]
    public void Defaults_are_the_clearly_sample_number()
    {
        Assert.Equal("201000000000", PublicSettingsDefaults.SupportWhatsAppNumber);
        Assert.Equal("01000000000", PublicSettingsDefaults.SupportWhatsAppDisplay);
    }

    [Fact]
    public async Task Passes_both_phone_formats_to_one_write_with_the_actor()
    {
        var settings = new Mock<ISettingsService>(MockBehavior.Strict);
        var actor = Guid.NewGuid();
        var key = AppSettingKeys.SupportWhatsAppNumber;
        var number = PublicSettingsDefaults.SupportWhatsAppNumber;
        var display = PublicSettingsDefaults.SupportWhatsAppDisplay;
        settings.Setup(s => s.UpdateExistingAsync(key, number, display, actor, default))
            .ReturnsAsync(new AppSetting(key, number, actor));
        var handler = new UpdateAppSettingCommandHandler(settings.Object, Mock.Of<ICaseUpdateService>(),
            NullLogger<UpdateAppSettingCommandHandler>.Instance);
        var result = await handler.Handle(new(key, number, display, actor), default);
        Assert.True(result.IsSuccess);
        Assert.Equal(actor, result.Data!.UpdatedBy);
        settings.Verify(s => s.UpdateExistingAsync(key, number, display, actor, default), Times.Once);
    }

    [Fact]
    public async Task Public_query_requests_only_public_keys_and_uses_existing_defaults()
    {
        var settings = new Mock<ISettingsService>(MockBehavior.Strict);
        // مفاتيح التواصل والأسماء الأربعة + مفتاح استقبال بلاغات
        // «بلّغ عن حالة» عشان المدخل يختفي وقت القفل، وبس
        var keys = AppSettingKeys.PublicContactAndIdentityKeys()
            .Append(AppSettingKeys.CaseReportsEnabled)
            .ToArray();
        Assert.Equal(5, keys.Length);
        Assert.DoesNotContain(AppSettingKeys.DeliveryLocationVerificationEnabled, keys);
        settings.Setup(s => s.GetByKeysAsync(It.Is<string[]>(k => k.SequenceEqual(keys)), default))
            .ReturnsAsync(Array.Empty<AppSetting>());
        var result = await new GetPublicSettingsQueryHandler(settings.Object).Handle(new(), default);
        Assert.True(result.IsSuccess);
        Assert.Equal(PublicSettingsDefaults.SupportWhatsAppNumber, result.Data!.SupportWhatsAppNumber);
        Assert.Equal(PublicSettingsDefaults.SupportWhatsAppDisplay, result.Data.SupportWhatsAppDisplay);
        Assert.Equal(PublicSettingsDefaults.VillageName, result.Data.VillageName);
        Assert.Equal(PublicSettingsDefaults.CommitteeName, result.Data.CommitteeName);
        // الافتراضي استقبال البلاغات شغال لو الصف لسه ما اتكتبش
        Assert.True(result.Data.CaseReportsEnabled);
    }

    [Fact]
    public async Task Public_query_reflects_closed_case_reports_intake()
    {
        var settings = new Mock<ISettingsService>(MockBehavior.Strict);
        settings.Setup(s => s.GetByKeysAsync(It.IsAny<string[]>(), default))
            .ReturnsAsync(new[]
            {
                new AppSetting(AppSettingKeys.CaseReportsEnabled, "false")
            });
        var result = await new GetPublicSettingsQueryHandler(settings.Object).Handle(new(), default);
        Assert.True(result.IsSuccess);
        Assert.False(result.Data!.CaseReportsEnabled);
    }
}
