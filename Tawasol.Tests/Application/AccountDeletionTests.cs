using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.ValueObjects;
using Tawasol.Infrastructure.Identity;
using Tawasol.Infrastructure.Persistence;
using Tawasol.Infrastructure.Services;
using Xunit;

namespace Tawasol.Tests.Application;

// حذف الحساب بطلب صاحبه: توثيق بكلمة السر، إيقاف فوري، تنفيذ بعد
// 30 يوم بإخفاء الهوية مع بقاء السجلات المالية مجهولة، إلغاء أثناء
// المهلة، ومسح صورة بطاقة المرفوض بعد 30 يوم من الرفض لا قبلها.
public class AccountDeletionTests
{
    private const string CorrectPassword = "correct-password";
    private static readonly DateTime Now = new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);

    private static AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"tawasol-account-deletion-{Guid.NewGuid()}")
            // تنفيذ الحذف بيشتغل في معاملة على SQL Server، وInMemory
            // ما بيدعمهاش فبيحذّر بدل ما ينفذها
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options);

    private sealed record Harness(
        AccountDeletionService Service,
        Mock<UserManager<User>> UserManager,
        Mock<SignInManager<User>> SignInManager);

    private static Harness Build(AppDbContext context, string[]? roles = null, User[]? hakims = null)
    {
        var userManager = new Mock<UserManager<User>>(
            new Mock<IUserStore<User>>().Object, null!, null!, null!, null!, null!, null!, null!, null!);
        userManager.Setup(m => m.GetRolesAsync(It.IsAny<User>()))
                   .ReturnsAsync((roles ?? Array.Empty<string>()).ToList());
        userManager.Setup(m => m.GetUsersInRoleAsync("Hakim"))
                   .ReturnsAsync((hakims ?? Array.Empty<User>()).ToList());

        var signInManager = new Mock<SignInManager<User>>(
            userManager.Object, Mock.Of<IHttpContextAccessor>(),
            Mock.Of<IUserClaimsPrincipalFactory<User>>(), null!, null!, null!, null!);
        signInManager.Setup(m => m.CheckPasswordSignInAsync(
                         It.IsAny<User>(), It.IsAny<string>(), true))
                     .ReturnsAsync((User _, string password, bool _) =>
                         password == CorrectPassword
                             ? SignInResult.Success
                             : SignInResult.Failed);

        var service = new AccountDeletionService(
            context, userManager.Object, signInManager.Object,
            Mock.Of<ILogger<AccountDeletionService>>());

        return new Harness(service, userManager, signInManager);
    }

    private static async Task<User> SeedUserAsync(
        AppDbContext context, string phone = "01000000000")
    {
        var user = new User("محمود يوسف", phone)
        {
            PasswordHash = "hashed-password",
            SecurityStamp = "original-stamp"
        };
        user.UpdateDeviceToken("device-token-1");
        context.Users.Add(user);
        await context.SaveChangesAsync();
        return user;
    }

    [Fact]
    public async Task Wrong_password_is_refused_and_nothing_changes()
    {
        await using var context = NewContext();
        var user = await SeedUserAsync(context);
        var refresh = new RefreshToken(user.Id, "hash", Now.AddDays(30));
        context.RefreshTokens.Add(refresh);
        await context.SaveChangesAsync();
        var h = Build(context);

        var result = await h.Service.RequestAsync(user.Id, "wrong", Now);

        Assert.False(result.IsSuccess);
        Assert.Contains(AccountDeletionErrors.InvalidPassword, result.Errors!);
        Assert.True(user.IsActive);
        Assert.Null(user.DeletionRequestedAt);
        Assert.Null(refresh.RevokedAt);
        Assert.Equal("device-token-1", user.DeviceToken);
    }

    [Fact]
    public async Task Correct_password_suspends_immediately_and_schedules_30_days()
    {
        await using var context = NewContext();
        var user = await SeedUserAsync(context);
        var refresh = new RefreshToken(user.Id, "hash", Now.AddDays(30));
        context.RefreshTokens.Add(refresh);
        await context.SaveChangesAsync();
        var h = Build(context);

        var result = await h.Service.RequestAsync(user.Id, CorrectPassword, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal("scheduled", result.Data!.Status);
        Assert.Equal(Now, result.Data.RequestedAt);
        Assert.Equal(Now.AddDays(30), result.Data.ScheduledDeletionAt);

        // إيقاف فوري: الحساب واقف، الجلسات مبطلة، توكن الإشعارات ممسوح
        Assert.False(user.IsActive);
        Assert.NotNull(refresh.RevokedAt);
        Assert.Null(user.DeviceToken);
        Assert.NotEqual("original-stamp", user.SecurityStamp);
        Assert.Equal(AccountAccessState.DeletionPending,
            await h.Service.GetAccessStateAsync(user.Id));

        var status = await h.Service.GetAsync(user.Id);
        Assert.True(status.IsSuccess);
        Assert.Equal(Now.AddDays(30), status.Data!.ScheduledDeletionAt);
    }

    [Fact]
    public async Task A_hakim_suspended_account_is_blocked_immediately()
    {
        await using var context = NewContext();
        var user = await SeedUserAsync(context);
        var h = Build(context);

        Assert.Equal(AccountAccessState.Normal,
            await h.Service.GetAccessStateAsync(user.Id));

        user.Suspend("مراجعة إدارية", Now);
        await context.SaveChangesAsync();

        Assert.Equal(AccountAccessState.Suspended,
            await h.Service.GetAccessStateAsync(user.Id));

        user.Reactivate();
        await context.SaveChangesAsync();
        Assert.Equal(AccountAccessState.Normal,
            await h.Service.GetAccessStateAsync(user.Id));
    }

    [Fact]
    public async Task A_pending_payment_of_a_deleted_account_waits_for_hakim_settlement()
    {
        await using var context = NewContext();
        var user = await SeedUserAsync(context);
        var donation = Donation.CreateFinancial(
            user.Id, 500m, proofPictureUrl: null, caseId: Guid.NewGuid());
        donation.SetReceipt(user.Id, "/uploads/receipts/receipt.jpg", "image/jpeg", Now);
        context.Donations.Add(donation);
        await context.SaveChangesAsync();

        var h = Build(context);
        await h.Service.RequestAsync(user.Id, CorrectPassword, Now);
        await h.Service.ProcessDueAsync(Now.AddDays(30));

        // الإيصال اتمسح مع الحذف، والطلب فضل معلّق بعلامة واضحة
        // للحكيم يحسمه موافقة أو رفض بسبب، مش معلّق من غير صاحب
        Assert.Equal(DonationStatus.Pending, donation.Status);
        Assert.Null(donation.ReceiptUrl);
        Assert.True(donation.NeedsHakimSettlement);
        Assert.Equal(Now.AddDays(30), donation.DonorDeletedAtUtc);

        donation.Reject("اتحذف حساب المتبرع والإيصال مش متاح للمراجعة");
        Assert.False(donation.NeedsHakimSettlement);
    }

    [Fact]
    public async Task Repeating_the_request_keeps_the_original_schedule()
    {
        await using var context = NewContext();
        var user = await SeedUserAsync(context);
        var h = Build(context);

        await h.Service.RequestAsync(user.Id, CorrectPassword, Now);
        var again = await h.Service.RequestAsync(
            user.Id, CorrectPassword, Now.AddDays(10));

        Assert.True(again.IsSuccess);
        Assert.Equal(Now, again.Data!.RequestedAt);
        Assert.Equal(Now.AddDays(30), again.Data.ScheduledDeletionAt);
    }

    [Fact]
    public async Task Cancelling_during_the_grace_period_reactivates_the_account()
    {
        await using var context = NewContext();
        var user = await SeedUserAsync(context);
        var h = Build(context);
        await h.Service.RequestAsync(user.Id, CorrectPassword, Now);

        var result = await h.Service.CancelAsync(user.Id, Now.AddDays(29));

        Assert.True(result.IsSuccess);
        Assert.Equal("cancelled", result.Data!.Status);
        Assert.True(user.IsActive);
        Assert.Null(user.DeletionRequestedAt);
        Assert.Equal(AccountAccessState.Normal,
            await h.Service.GetAccessStateAsync(user.Id));

        var status = await h.Service.GetAsync(user.Id);
        Assert.False(status.IsSuccess);
        Assert.Contains(AccountDeletionErrors.NotRequested, status.Errors!);
    }

    [Fact]
    public async Task Cancelling_after_the_due_date_is_refused()
    {
        await using var context = NewContext();
        var user = await SeedUserAsync(context);
        var h = Build(context);
        await h.Service.RequestAsync(user.Id, CorrectPassword, Now);

        var result = await h.Service.CancelAsync(user.Id, Now.AddDays(30));

        Assert.False(result.IsSuccess);
        Assert.Contains(AccountDeletionErrors.AlreadyDue, result.Errors!);
        Assert.False(user.IsActive);
    }

    [Fact]
    public async Task Nothing_is_deleted_before_the_30_days_pass()
    {
        await using var context = NewContext();
        var user = await SeedUserAsync(context);
        var h = Build(context);
        await h.Service.RequestAsync(user.Id, CorrectPassword, Now);

        var run = await h.Service.ProcessDueAsync(Now.AddDays(29));

        Assert.Equal(0, run.AccountsDeleted);
        Assert.Null(user.DeletedAt);
        Assert.Equal("محمود يوسف", user.FullName);
    }

    [Fact]
    public async Task Execution_anonymizes_the_user_and_keeps_financial_records()
    {
        await using var context = NewContext();
        var user = await SeedUserAsync(context);
        user.SubmitIdentity("/uploads/identity/card.jpg", "image/jpeg", Now.AddDays(-40));

        var donation = Donation.CreateFinancial(
            user.Id, 500m, "/uploads/receipts/proof.jpg", caseId: Guid.NewGuid());
        donation.SetReceipt(user.Id, "/uploads/receipts/receipt.jpg", "image/jpeg", Now);
        donation.Verify();
        context.Donations.Add(donation);

        var pledge = new InKindDonation(
            user.Id, Guid.NewGuid(), ItemCondition.New, 1, "/uploads/pledges/evidence.jpg");
        pledge.Verify();
        pledge.SubmitProof(user.Id, "/uploads/pledges/proof.jpg", Now);
        pledge.MarkAsDelivered("/uploads/pledges/delivery.jpg");
        context.InKindDonations.Add(pledge);

        var @case = new Case(
            "حالة علاج", "وصف الحالة", null, 10000m, CaseItemType.Monetary, user.Id,
            new Location(30.0, 31.0),
            new Dictionary<string, string>
            {
                ["beneficiaryName"] = "اسم المستفيد",
                ["beneficiaryPhone"] = "01000000000",
                ["aidType"] = "علاج"
            });
        context.Cases.Add(@case);

        context.Notifications.Add(new Notification(user.Id, "عنوان", "رسالة"));
        context.PointsTransactions.Add(new PointsTransaction(
            user.Id, 10, PointsTransactionReason.FinancialDonationVerified));
        context.RefreshTokens.Add(new RefreshToken(user.Id, "hash", Now.AddDays(30)));

        var role = new IdentityRole<Guid>("GeneralUser");
        context.Roles.Add(role);
        context.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
        await context.SaveChangesAsync();

        var h = Build(context);
        await h.Service.RequestAsync(user.Id, CorrectPassword, Now);

        var run = await h.Service.ProcessDueAsync(Now.AddDays(30));

        Assert.Equal(1, run.AccountsDeleted);

        // الهوية اتجهّلت: مفيش اسم ولا رقم ولا كلمة سر ولا بطاقة،
        // والرقم الأصلي اتحرر من غير ربط بالحساب القديم
        Assert.Equal(Now.AddDays(30), user.DeletedAt);
        Assert.Equal("حساب محذوف", user.FullName);
        Assert.StartsWith("deleted-", user.PhoneNumber);
        Assert.Null(user.PasswordHash);
        Assert.Null(user.DeviceToken);
        Assert.Null(user.IdentityImageUrl);
        Assert.False(await context.Users.AnyAsync(u => u.PhoneNumber == "01000000000"));
        Assert.Equal(AccountAccessState.Deleted,
            await h.Service.GetAccessStateAsync(user.Id));

        // السجل المالي فضل مجهول بنفس المبلغ والحالة وكود التتبع
        var keptDonation = await context.Donations.SingleAsync();
        Assert.Equal(500m, keptDonation.Amount);
        Assert.Equal(DonationStatus.Verified, keptDonation.Status);
        Assert.True(keptDonation.IsAnonymous);
        Assert.Null(keptDonation.ReceiptUrl);
        Assert.Null(keptDonation.ProofPictureUrl);
        Assert.NotNull(keptDonation.ReferenceCode);

        var keptPledge = await context.InKindDonations.SingleAsync();
        Assert.True(keptPledge.IsAnonymous);
        Assert.Null(keptPledge.EvidencePhotoUrl);
        Assert.Null(keptPledge.ProofPhotoUrl);
        Assert.Equal("/uploads/pledges/delivery.jpg", keptPledge.DeliveryPhotoUrl);

        // الحالة فضلت مع حجب الاسم والتواصل ومسح الحساس والموقع الدقيق
        var keptCase = await context.Cases.SingleAsync();
        Assert.True(keptCase.HideName);
        Assert.True(keptCase.HideContact);
        Assert.Null(keptCase.Location);
        Assert.Equal("علاج", keptCase.ExtraDetails["aidType"]);
        Assert.False(keptCase.ExtraDetails.ContainsKey("beneficiaryName"));
        Assert.False(keptCase.ExtraDetails.ContainsKey("beneficiaryPhone"));

        // البيانات الشخصية والتشغيلية اتمسحت
        Assert.Empty(await context.Notifications.ToListAsync());
        Assert.Empty(await context.PointsTransactions.ToListAsync());
        Assert.Empty(await context.RefreshTokens.ToListAsync());
        Assert.Empty(await context.UserRoles.ToListAsync());

        // الملفات الشخصية دخلت طابور الحذف، وصورة التسليم لا
        var queued = await context.PendingFileDeletions
            .Select(f => f.FilePath).ToListAsync();
        Assert.Contains("/uploads/identity/card.jpg", queued);
        Assert.Contains("/uploads/receipts/receipt.jpg", queued);
        Assert.Contains("/uploads/receipts/proof.jpg", queued);
        Assert.Contains("/uploads/pledges/evidence.jpg", queued);
        Assert.Contains("/uploads/pledges/proof.jpg", queued);
        Assert.DoesNotContain("/uploads/pledges/delivery.jpg", queued);

        // تشغيلة تانية ما بتعملش حاجة
        var secondRun = await h.Service.ProcessDueAsync(Now.AddDays(31));
        Assert.Equal(0, secondRun.AccountsDeleted);
    }

    [Fact]
    public async Task Rejected_identity_image_is_deleted_only_after_30_days()
    {
        await using var context = NewContext();
        var user = await SeedUserAsync(context);
        user.SubmitIdentity("/uploads/identity/rejected.jpg", "image/jpeg", Now.AddDays(-40));
        user.ReviewIdentity(false, "مش واضحة", Guid.NewGuid(), Now);
        await context.SaveChangesAsync();
        var h = Build(context);

        // قبل المدة: الصورة والمرجع زي ما هم
        var early = await h.Service.ProcessDueAsync(Now.AddDays(29));
        Assert.Equal(0, early.RejectedIdentityImagesDeleted);
        Assert.Equal("/uploads/identity/rejected.jpg", user.IdentityImageUrl);
        Assert.Empty(await context.PendingFileDeletions.ToListAsync());

        // بعد المدة: المرجع اتمسح والملف دخل الطابور، والحالة والسبب فضلوا
        var due = await h.Service.ProcessDueAsync(Now.AddDays(30));
        Assert.Equal(1, due.RejectedIdentityImagesDeleted);
        Assert.Null(user.IdentityImageUrl);
        Assert.Equal(UserIdentityStatus.Rejected, user.IdentityStatus);
        Assert.Equal("مش واضحة", user.IdentityRejectedReason);
        var queued = await context.PendingFileDeletions.Select(f => f.FilePath).ToListAsync();
        Assert.Contains("/uploads/identity/rejected.jpg", queued);
    }

    [Fact]
    public async Task Pending_and_approved_identity_images_are_not_touched_by_the_rejected_cleanup()
    {
        await using var context = NewContext();

        var pending = await SeedUserAsync(context, "01000000001");
        pending.SubmitIdentity("/uploads/identity/pending.jpg", "image/jpeg", Now.AddDays(-60));

        var approved = await SeedUserAsync(context, "01000000002");
        approved.SubmitIdentity("/uploads/identity/approved.jpg", "image/jpeg", Now.AddDays(-60));
        // الاعتماد بيمسح المرجع فوراً أصلاً، قبل أي جدولة
        approved.ReviewIdentity(true, null, Guid.NewGuid(), Now.AddDays(-59));
        Assert.Null(approved.IdentityImageUrl);
        await context.SaveChangesAsync();

        var h = Build(context);
        var run = await h.Service.ProcessDueAsync(Now);

        Assert.Equal(0, run.RejectedIdentityImagesDeleted);
        Assert.Equal("/uploads/identity/pending.jpg", pending.IdentityImageUrl);
    }

    [Fact]
    public async Task The_last_active_hakim_cannot_delete_his_account()
    {
        await using var context = NewContext();
        var user = await SeedUserAsync(context);
        var h = Build(context, roles: new[] { "Hakim" }, hakims: new[] { user });

        var result = await h.Service.RequestAsync(user.Id, CorrectPassword, Now);

        Assert.False(result.IsSuccess);
        Assert.Contains(AccountDeletionErrors.LastHakim, result.Errors!);
        Assert.True(user.IsActive);
    }

    [Fact]
    public async Task A_suspended_account_cannot_request_deletion_in_app()
    {
        await using var context = NewContext();
        var user = await SeedUserAsync(context);
        user.Suspend("سبب", Now);
        await context.SaveChangesAsync();
        var h = Build(context);

        var result = await h.Service.RequestAsync(user.Id, CorrectPassword, Now);

        Assert.False(result.IsSuccess);
        Assert.Contains(AccountDeletionErrors.AccountSuspended, result.Errors!);
    }

    [Fact]
    public async Task Login_during_the_grace_period_is_allowed_only_to_cancel()
    {
        await using var context = NewContext();
        var user = await SeedUserAsync(context);
        user.RequestDeletion(DateTime.UtcNow.AddDays(-1));
        await context.SaveChangesAsync();

        var service = BuildIdentityService(context, user);
        var result = await service.LoginAsync(user.PhoneNumber!, CorrectPassword);

        // الدخول بيعدي بكلمة السر، ووسيط الحماية في الـAPI بيقيّد
        // التوكن لمسار الحذف والخروج بس طول ما الطلب قائم
        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Login_after_the_due_date_is_refused()
    {
        await using var context = NewContext();
        var user = await SeedUserAsync(context);
        user.RequestDeletion(DateTime.UtcNow.AddDays(-31));
        await context.SaveChangesAsync();

        var service = BuildIdentityService(context, user);
        var result = await service.LoginAsync(user.PhoneNumber!, CorrectPassword);

        Assert.False(result.IsSuccess);
    }

    private static IdentityService BuildIdentityService(AppDbContext context, User user)
    {
        var userManager = new Mock<UserManager<User>>(
            new Mock<IUserStore<User>>().Object, null!, null!, null!, null!, null!, null!, null!, null!);
        userManager.Setup(m => m.FindByNameAsync(user.PhoneNumber!)).ReturnsAsync(user);
        userManager.Setup(m => m.GetRolesAsync(user))
                   .ReturnsAsync(new List<string> { "GeneralUser" });

        var signInManager = new Mock<SignInManager<User>>(
            userManager.Object, Mock.Of<IHttpContextAccessor>(),
            Mock.Of<IUserClaimsPrincipalFactory<User>>(), null!, null!, null!, null!);
        signInManager.Setup(m => m.CheckPasswordSignInAsync(user, CorrectPassword, true))
                     .ReturnsAsync(SignInResult.Success);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Secret"] = new string('k', 40),
                ["Jwt:Issuer"] = "TawasolAPI",
                ["Jwt:Audience"] = "TawasolFlutterApp"
            })
            .Build();

        return new IdentityService(
            userManager.Object,
            signInManager.Object,
            new Mock<RoleManager<IdentityRole<Guid>>>(
                new Mock<IRoleStore<IdentityRole<Guid>>>().Object,
                null!, null!, null!, null!).Object,
            context,
            configuration);
    }
}
