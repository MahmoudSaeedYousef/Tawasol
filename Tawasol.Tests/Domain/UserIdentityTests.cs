using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Xunit;

namespace Tawasol.Tests.Domain;

// تأكيد الهوية: صورة بطاقة، مراجعة حكيم، وقرار. المستخدم يقدر يستبدل صورته
// بعد الرفض بس، مش وهو مستني ولا بعد التأكيد.
public class UserIdentityTests
{
    private static User NewUser() => new("محمود يوسف", "01000000000");

    [Fact]
    public void A_new_user_has_not_submitted_an_identity()
    {
        var user = NewUser();

        Assert.Equal(UserIdentityStatus.NotSubmitted, user.IdentityStatus);
        Assert.Null(user.IdentityImageUrl);
        Assert.False(user.IsIdentityVerified);
    }

    [Fact]
    public void Submitting_an_image_puts_the_user_in_the_review_queue()
    {
        var user = NewUser();
        var submittedAt = DateTime.UtcNow;

        user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", submittedAt);

        Assert.Equal(UserIdentityStatus.Pending, user.IdentityStatus);
        Assert.Equal("/uploads/identity/a.jpg", user.IdentityImageUrl);
        Assert.Equal("image/jpeg", user.IdentityImageContentType);
        Assert.Equal(submittedAt, user.IdentitySubmittedAt);
        Assert.False(user.IsIdentityVerified);
    }

    [Fact]
    public void A_user_under_review_cannot_replace_the_image()
    {
        var user = NewUser();
        user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", DateTime.UtcNow);

        Assert.Throws<DomainException>(() =>
            user.SubmitIdentity("/uploads/identity/b.jpg", "image/jpeg", DateTime.UtcNow));
    }

    [Fact]
    public void A_verified_user_cannot_resubmit()
    {
        var user = NewUser();
        user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", DateTime.UtcNow);
        user.ReviewIdentity(true, null, Guid.NewGuid(), DateTime.UtcNow);

        Assert.Throws<DomainException>(() =>
            user.SubmitIdentity("/uploads/identity/b.jpg", "image/jpeg", DateTime.UtcNow));
    }

    [Fact]
    public void The_hakim_approval_makes_the_identity_verified()
    {
        var user = NewUser();
        var reviewer = Guid.NewGuid();
        user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", DateTime.UtcNow);

        user.ReviewIdentity(true, null, reviewer, DateTime.UtcNow);

        Assert.Equal(UserIdentityStatus.Verified, user.IdentityStatus);
        Assert.True(user.IsIdentityVerified);
        Assert.Equal(reviewer, user.IdentityReviewedBy);
        Assert.Null(user.IdentityRejectedReason);

        // الاعتماد بيحذف مرجع صورة البطاقة زي نص الخصوصية؛ وقت الاعتماد
        // ومراجعه ووقت الرفع بيفضلوا للسجل
        Assert.Null(user.IdentityImageUrl);
        Assert.Null(user.IdentityImageContentType);
        Assert.NotNull(user.IdentitySubmittedAt);
        Assert.NotNull(user.IdentityReviewedAt);
    }

    [Fact]
    public void The_hakim_rejection_keeps_the_reason()
    {
        var user = NewUser();
        user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", DateTime.UtcNow);

        user.ReviewIdentity(false, "  الصورة مش واضحة  ", Guid.NewGuid(), DateTime.UtcNow);

        Assert.Equal(UserIdentityStatus.Rejected, user.IdentityStatus);
        Assert.False(user.IsIdentityVerified);
        Assert.Equal("الصورة مش واضحة", user.IdentityRejectedReason);

        // الرفض بيحتفظ بالصورة لحد ما المستخدم يرفع غيرها
        Assert.Equal("/uploads/identity/a.jpg", user.IdentityImageUrl);
        Assert.Equal("image/jpeg", user.IdentityImageContentType);
    }

    [Fact]
    public void Rejecting_identity_without_a_written_reason_is_refused()
    {
        var user = NewUser();
        user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", DateTime.UtcNow);

        Assert.Throws<DomainException>(() =>
            user.ReviewIdentity(false, null, Guid.NewGuid(), DateTime.UtcNow));
        Assert.Throws<DomainException>(() =>
            user.ReviewIdentity(false, "   ", Guid.NewGuid(), DateTime.UtcNow));
        Assert.Equal(UserIdentityStatus.Pending, user.IdentityStatus);
    }

    [Fact]
    public void A_rejected_user_can_submit_a_new_image_and_the_old_reason_is_cleared()
    {
        var user = NewUser();
        user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", DateTime.UtcNow);
        user.ReviewIdentity(false, "الصورة مش واضحة", Guid.NewGuid(), DateTime.UtcNow);

        user.SubmitIdentity("/uploads/identity/b.jpg", "image/jpeg", DateTime.UtcNow);

        Assert.Equal(UserIdentityStatus.Pending, user.IdentityStatus);
        Assert.Null(user.IdentityRejectedReason);
        Assert.Equal("/uploads/identity/b.jpg", user.IdentityImageUrl);
        Assert.Null(user.IdentityReviewedAt);
    }

    [Fact]
    public void A_review_without_a_pending_image_is_refused()
    {
        var user = NewUser();

        Assert.Throws<DomainException>(() =>
            user.ReviewIdentity(true, null, Guid.NewGuid(), DateTime.UtcNow));
    }

    [Fact]
    public void A_review_needs_a_reviewer()
    {
        var user = NewUser();
        user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", DateTime.UtcNow);

        Assert.Throws<DomainException>(() =>
            user.ReviewIdentity(true, null, Guid.Empty, DateTime.UtcNow));
    }
}
