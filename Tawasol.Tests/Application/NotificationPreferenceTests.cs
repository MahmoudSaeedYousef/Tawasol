using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Tawasol.Application.Features.Notifications.Commands.UpdateNotificationPreference;
using Tawasol.Application.Features.Notifications.Queries.GetNotificationPreference;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Infrastructure.Persistence;
using Tawasol.Infrastructure.Services;
using Xunit;

namespace Tawasol.Tests.Application;

// سويتش الإشعارات: التفضيل بيتحفظ على الحساب، وFcmService ما بيبعتش
// push لتوكن صاحبه قافل الإشعارات.
public class NotificationPreferenceTests
{
    [Fact]
    public void NewUser_NotificationsEnabledByDefault()
    {
        var user = new User("مستخدم", "01000000000");
        Assert.True(user.NotificationsEnabled);
    }

    [Fact]
    public async Task UpdatePreference_PersistsOnAccount()
    {
        var user = new User("مستخدم", "01000000000");
        var repo = new Mock<IUserRepository>();
        repo.Setup(r => r.GetByIdAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        var uow = new Mock<IUnitOfWork>();
        var handler = new UpdateNotificationPreferenceCommandHandler(repo.Object, uow.Object);

        var result = await handler.Handle(
            new UpdateNotificationPreferenceCommand(user.Id, false), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(result.Data);
        Assert.False(user.NotificationsEnabled);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetPreference_ReturnsAccountValue()
    {
        var user = new User("مستخدم", "01000000000");
        user.SetNotificationsEnabled(false);
        var repo = new Mock<IUserRepository>();
        repo.Setup(r => r.GetByIdAsync(user.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);
        var handler = new GetNotificationPreferenceQueryHandler(repo.Object);

        var result = await handler.Handle(
            new GetNotificationPreferenceQuery(user.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(result.Data);
    }

    [Fact]
    public async Task Fcm_DoesNotSend_WhenOwnerTurnedNotificationsOff()
    {
        var logger = new ListLogger();
        await using var db = CreateDb();
        var user = new User("مستخدم", "01000000000");
        user.UpdateDeviceToken("device-token-off");
        user.SetNotificationsEnabled(false);
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var fcm = new FcmService(CreateConfig(), logger, db);
        var result = await fcm.SendNotificationAsync("device-token-off", "عنوان", "نص");

        Assert.Equal(Tawasol.Application.Interfaces.Services.FcmSendOutcome.Skipped, result.Outcome);
        Assert.Contains(logger.Messages, m => m.Contains("notifications are off"));
    }

    [Fact]
    public async Task Fcm_DoesNotSend_WhenTokenHasNoOwner()
    {
        var logger = new ListLogger();
        await using var db = CreateDb();

        var fcm = new FcmService(CreateConfig(), logger, db);
        var result = await fcm.SendNotificationAsync("orphan-token", "عنوان", "نص");

        Assert.Equal(Tawasol.Application.Interfaces.Services.FcmSendOutcome.Skipped, result.Outcome);
        Assert.Contains(logger.Messages, m => m.Contains("notifications are off"));
    }

    [Fact]
    public async Task Fcm_PassesGate_WhenOwnerEnabled()
    {
        // Firebase مش مهيأ في الاختبار، فالإرسال بيقف بعد البوابة من غير
        // ما يسجل تخطي بسبب الإطفاء.
        var logger = new ListLogger();
        await using var db = CreateDb();
        var user = new User("مستخدم", "01000000000");
        user.UpdateDeviceToken("device-token-on");
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var fcm = new FcmService(CreateConfig(), logger, db);
        var result = await fcm.SendNotificationAsync("device-token-on", "عنوان", "نص");

        // عدّى بوابة التفضيل ووقف عند غياب تهيئة Firebase،
        // والنتيجة قابلة للقياس بدل صمت.
        Assert.Equal("firebase_not_configured", result.ErrorCode);
        Assert.True(result.IsRetryable);
        Assert.DoesNotContain(logger.Messages, m => m.Contains("notifications are off"));
    }

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }

    private static IConfiguration CreateConfig() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Firebase:RequireRegisterVerification"] = "false",
            })
            .Build();

    private sealed class ListLogger : ILogger<FcmService>
    {
        public List<string> Messages { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }
}
