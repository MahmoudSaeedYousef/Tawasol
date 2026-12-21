using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.ValueObjects;
using Xunit;

namespace Tawasol.Tests.Domain;

// قرارات محمود 2026-12-19: مفيش OTP، التسجيل طلب عند الحكيم،
// صيغة واحدة لرقم الموبايل، واسترداد كلمة سر برابط 30 دقيقة.
public class RegistrationApprovalTests
{
    [Theory]
    [InlineData("01000000000", "01000000000")]
    [InlineData("+201000000000", "01000000000")]
    [InlineData("002010000000000", "01000000000")]
    [InlineData("201000000000", "01000000000")]
    [InlineData("010 0000 0000", "01000000000")]
    [InlineData("٠١٠٠٠٠٠٠٠٠٠", "01000000000")]
    public void Phone_normalizes_to_one_format(string input, string expected)
        => Assert.Equal(expected, PhoneNumber.Normalize(input));

    [Fact]
    public void Phone_variants_cover_legacy_formats()
    {
        var variants = PhoneNumber.Variants("+201000000000");
        Assert.Contains("01000000000", variants);
        Assert.Contains("+201000000000", variants);
        Assert.Contains("002010000000000", variants);
        Assert.Contains("201000000000", variants);
    }

    [Fact]
    public void New_registration_waits_for_hakim_and_rejection_needs_a_reason()
    {
        var user = new User("مستخدم جديد", "01000000000");
        // الإنشاء الداخلي معتمد افتراضيًا، ومسار التسجيل العام بس
        // هو اللي بيحطه منتظر
        Assert.True(user.IsRegistrationApproved);

        user.MarkRegistrationPending();
        Assert.Equal(UserRegistrationStatus.PendingApproval, user.RegistrationStatus);
        Assert.False(user.IsRegistrationApproved);

        Assert.Throws<DomainException>(() =>
            user.ReviewRegistration(false, "  ", Guid.NewGuid(), DateTime.UtcNow));

        user.ReviewRegistration(false, "الرقم مش بتاعه", Guid.NewGuid(), DateTime.UtcNow);
        Assert.Equal(UserRegistrationStatus.Rejected, user.RegistrationStatus);
        Assert.Equal("الرقم مش بتاعه", user.RegistrationRejectedReason);

        // الحكيم يقدر يعيد اعتماد المرفوض
        user.ReviewRegistration(true, null, Guid.NewGuid(), DateTime.UtcNow);
        Assert.True(user.IsRegistrationApproved);
        Assert.Null(user.RegistrationRejectedReason);
    }

    [Fact]
    public void Password_reset_link_lives_30_minutes_and_works_once()
    {
        var now = DateTime.UtcNow;
        var request = new PasswordResetRequest(Guid.NewGuid(), now);
        request.Approve(Guid.NewGuid(), "hash", now);

        Assert.Equal(now.AddMinutes(30), request.TokenExpiresAtUtc);
        Assert.False(request.IsTokenExpired(now.AddMinutes(29)));
        Assert.True(request.IsTokenExpired(now.AddMinutes(30)));

        Assert.Throws<DomainException>(() => request.MarkUsed(now.AddMinutes(31)));

        request.MarkUsed(now.AddMinutes(10));
        Assert.Equal(PasswordResetRequestStatus.Used, request.Status);
        Assert.Null(request.TokenHash);
    }
}
