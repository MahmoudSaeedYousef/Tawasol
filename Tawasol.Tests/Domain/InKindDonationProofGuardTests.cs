using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Xunit;

namespace Tawasol.Tests.Domain;

// الفحص اللي بيتنفذ قبل حفظ الملف: نفس قواعد الرفع من غير ما نلمس الصورة
public class InKindDonationProofGuardTests
{
    private static readonly Guid DonorId = Guid.NewGuid();

    private static InKindDonation AcceptedPledge()
    {
        var pledge = new InKindDonation(DonorId, Guid.NewGuid(), ItemCondition.New, 1);
        pledge.Verify();
        return pledge;
    }

    [Fact]
    public void The_owner_of_an_accepted_pledge_can_submit_a_proof()
    {
        var pledge = AcceptedPledge();

        pledge.EnsureCanSubmitProof(DonorId);
    }

    [Fact]
    public void Someone_else_cannot_submit_a_proof()
    {
        var pledge = AcceptedPledge();

        Assert.Throws<DomainException>(() => pledge.EnsureCanSubmitProof(Guid.NewGuid()));
    }

    [Fact]
    public void A_pending_pledge_cannot_take_a_proof()
    {
        var pledge = new InKindDonation(DonorId, Guid.NewGuid(), ItemCondition.New, 1);

        Assert.Throws<DomainException>(() => pledge.EnsureCanSubmitProof(DonorId));
    }

    [Fact]
    public void A_pledge_that_already_has_a_proof_cannot_take_another()
    {
        var pledge = AcceptedPledge();
        pledge.SubmitProof(DonorId, "proofs/a.jpg", DateTime.UtcNow);

        Assert.Throws<DomainException>(() => pledge.EnsureCanSubmitProof(DonorId));
    }
}
