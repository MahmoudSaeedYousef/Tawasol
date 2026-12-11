using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Xunit;

namespace Tawasol.Tests.Domain;

// إثبات التعهد: بعد القبول بيبدأ ميعاد 48 ساعة، والمتعهد يرفع صورة الإثبات.
public class InKindDonationProofTests
{
    private static readonly Guid DonorId = Guid.NewGuid();

    private static InKindDonation Pledge(Guid? donorId = null) =>
        new(donorId ?? DonorId, Guid.NewGuid(), ItemCondition.New, 2);

    [Fact]
    public void Accepting_a_pledge_starts_a_forty_eight_hour_proof_deadline()
    {
        var pledge = Pledge();
        var before = DateTime.UtcNow;

        pledge.Verify();

        Assert.NotNull(pledge.ProofDeadline);
        Assert.InRange(pledge.ProofDeadline!.Value,
            before.AddHours(48).AddMinutes(-1),
            DateTime.UtcNow.AddHours(48).AddMinutes(1));
        Assert.Null(pledge.ProofSubmittedAt);
    }

    [Fact]
    public void A_pledge_that_is_not_accepted_cannot_take_a_proof()
    {
        var pledge = Pledge();

        Assert.Throws<DomainException>(() => pledge.SubmitProof(DonorId, "proofs/a.jpg", DateTime.UtcNow));
    }

    [Fact]
    public void Another_persons_pledge_cannot_take_a_proof()
    {
        var pledge = Pledge();
        pledge.Verify();

        Assert.Throws<DomainException>(() => pledge.SubmitProof(Guid.NewGuid(), "proofs/a.jpg", DateTime.UtcNow));
        Assert.Null(pledge.ProofSubmittedAt);
    }

    [Fact]
    public void The_donor_can_submit_the_proof_once()
    {
        var pledge = Pledge();
        pledge.Verify();
        var submittedAt = DateTime.UtcNow;

        pledge.SubmitProof(DonorId, "proofs/a.jpg", submittedAt);

        Assert.Equal("proofs/a.jpg", pledge.ProofPhotoUrl);
        Assert.Equal(submittedAt, pledge.ProofSubmittedAt);
    }

    [Fact]
    public void A_second_proof_is_refused()
    {
        var pledge = Pledge();
        pledge.Verify();
        pledge.SubmitProof(DonorId, "proofs/a.jpg", DateTime.UtcNow);

        Assert.Throws<DomainException>(() => pledge.SubmitProof(DonorId, "proofs/b.jpg", DateTime.UtcNow));
        Assert.Equal("proofs/a.jpg", pledge.ProofPhotoUrl);
    }

    [Fact]
    public void A_proof_after_the_deadline_is_accepted_and_keeps_its_real_time()
    {
        var pledge = Pledge();
        pledge.Verify();
        var late = pledge.ProofDeadline!.Value.AddHours(5);

        pledge.SubmitProof(DonorId, "proofs/late.jpg", late);

        Assert.Equal(late, pledge.ProofSubmittedAt);
        Assert.True(pledge.ProofSubmittedAt > pledge.ProofDeadline);
    }

    [Fact]
    public void A_proof_without_a_picture_is_refused()
    {
        var pledge = Pledge();
        pledge.Verify();

        Assert.Throws<DomainException>(() => pledge.SubmitProof(DonorId, "   ", DateTime.UtcNow));
    }
}
