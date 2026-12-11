using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Xunit;

namespace Tawasol.Tests.Domain;

// اللي بيتعرض في «تعهداتي» عن إثبات التعهد
public class InKindDonationProofViewTests
{
    private static readonly Guid DonorId = Guid.NewGuid();

    private static InKindDonation Pledge() =>
        new(DonorId, Guid.NewGuid(), ItemCondition.New, 1);

    [Fact]
    public void A_pending_pledge_does_not_ask_for_a_proof_yet()
    {
        var pledge = Pledge();

        Assert.False(pledge.RequiresProof);
        Assert.False(pledge.ProofSubmitted);
        Assert.Null(pledge.ProofDeadline);
    }

    [Fact]
    public void An_accepted_pledge_asks_for_a_proof_and_shows_the_deadline()
    {
        var pledge = Pledge();

        pledge.Verify();

        Assert.True(pledge.RequiresProof);
        Assert.False(pledge.ProofSubmitted);
        Assert.NotNull(pledge.ProofDeadline);
    }

    [Fact]
    public void A_pledge_with_a_proof_no_longer_asks_for_one()
    {
        var pledge = Pledge();
        pledge.Verify();

        pledge.SubmitProof(DonorId, "proofs/a.jpg", DateTime.UtcNow);

        Assert.False(pledge.RequiresProof);
        Assert.True(pledge.ProofSubmitted);
        Assert.Equal("proofs/a.jpg", pledge.ProofPhotoUrl);
    }

    [Fact]
    public void A_delivered_pledge_does_not_ask_for_a_proof()
    {
        var pledge = Pledge();
        pledge.Verify();

        pledge.MarkAsDelivered("deliveries/a.jpg");

        Assert.False(pledge.RequiresProof);
    }
}
