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
    [InlineData(AppSettingKeys.FeedbackEnabled, "maybe", null)]
    [InlineData(AppSettingKeys.FeedbackEnabled, "false", "01000000000")]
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

    // مفتاح استقبال الشكاوى والاقتراحات عند الحكيم: true/false
    // بس، وبيتخزن بصيغته الموحدة مع مين عدّله
    [Fact]
    public async Task Feedback_switch_accepts_only_true_or_false()
    {
        var settings = new Mock<ISettingsService>(MockBehavior.Strict);
        var actor = Guid.NewGuid();
        settings.Setup(s => s.UpdateExistingAsync(
                AppSettingKeys.FeedbackEnabled, "false", null, actor, default))
            .ReturnsAsync(new AppSetting(AppSettingKeys.FeedbackEnabled, "false", actor));
        var handler = new UpdateAppSettingCommandHandler(settings.Object, Mock.Of<ICaseUpdateService>(),
            NullLogger<UpdateAppSettingCommandHandler>.Instance);
        var result = await handler.Handle(
            new(AppSettingKeys.FeedbackEnabled, "False", null, actor), default);
        Assert.True(result.IsSuccess);
        Assert.Equal("false", result.Data!.Value);
    }

    [Fact]
    public async Task Public_query_requests_only_six_keys_and_uses_existing_defaults()
    {
        var settings = new Mock<ISettingsService>(MockBehavior.Strict);
        // المفاتيح العامة الخمسة (التواصل والأسماء ومفتاح الشكاوى)
        // + مفتاح استقبال بلاغات «بلّغ عن حالة»، وبس
        var keys = AppSettingKeys.PublicSettingsKeys()
            .Append(AppSettingKeys.CaseReportsEnabled)
            .ToArray();
        Assert.Equal(6, keys.Length);
        Assert.Contains(AppSettingKeys.FeedbackEnabled, keys);
        Assert.Contains(AppSettingKeys.CaseReportsEnabled, keys);
        Assert.DoesNotContain(AppSettingKeys.DeliveryLocationVerificationEnabled, keys);
        settings.Setup(s => s.GetByKeysAsync(It.Is<string[]>(k => k.SequenceEqual(keys)), default))
            .ReturnsAsync(Array.Empty<AppSetting>());
        var result = await new GetPublicSettingsQueryHandler(settings.Object).Handle(new(), default);
        Assert.True(result.IsSuccess);
        Assert.Equal(PublicSettingsDefaults.SupportWhatsAppNumber, result.Data!.SupportWhatsAppNumber);
        Assert.Equal(PublicSettingsDefaults.SupportWhatsAppDisplay, result.Data.SupportWhatsAppDisplay);
        Assert.Equal(PublicSettingsDefaults.VillageName, result.Data.VillageName);
        Assert.Equal(PublicSettingsDefaults.CommitteeName, result.Data.CommitteeName);
        // الافتراضي استقبال البلاغات والشكاوى شغال لو الصفوف لسه ما اتكتبتش
        Assert.True(result.Data.CaseReportsEnabled);
        Assert.True(result.Data.FeedbackEnabled);
    }

    [Fact]
    public async Task Public_query_reports_feedback_disabled_when_hakim_closed_it()
    {
        var settings = new Mock<ISettingsService>(MockBehavior.Strict);
        settings.Setup(s => s.GetByKeysAsync(It.IsAny<string[]>(), default))
            .ReturnsAsync(new[]
            {
                new AppSetting(AppSettingKeys.FeedbackEnabled, "false")
            });
        var result = await new GetPublicSettingsQueryHandler(settings.Object).Handle(new(), default);
        Assert.True(result.IsSuccess);
        Assert.False(result.Data!.FeedbackEnabled);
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
