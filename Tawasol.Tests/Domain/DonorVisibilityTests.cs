using Tawasol.Application.Common.Security;
using Xunit;

namespace Tawasol.Tests.Domain;

// إخفاء هوية المتبرع: الحقيقي للحكيم ولصاحب التبرع، والنص البديل لأي حد تاني.
public class DonorVisibilityTests
{
    private static readonly Guid DonorId = Guid.NewGuid();

    [Fact]
    public void An_anonymous_pledge_shows_the_pledge_label_to_other_viewers()
    {
        var name = DonorVisibility.ResolveName(
            isAnonymous: true,
            donorName: "أحمد محمود",
            isInKind: true,
            donorId: DonorId,
            viewerId: Guid.NewGuid(),
            viewerRole: "GeneralUser");

        Assert.Equal(DonorVisibility.AnonymousPledgeLabel, name);
    }

    [Fact]
    public void An_anonymous_donation_shows_the_donation_label_to_other_viewers()
    {
        var name = DonorVisibility.ResolveName(
            isAnonymous: true,
            donorName: "أحمد محمود",
            isInKind: false,
            donorId: DonorId,
            viewerId: Guid.NewGuid(),
            viewerRole: "GeneralUser");

        Assert.Equal(DonorVisibility.AnonymousDonationLabel, name);
    }

    [Fact]
    public void The_donor_sees_his_own_real_name_even_when_anonymous()
    {
        var name = DonorVisibility.ResolveName(
            isAnonymous: true,
            donorName: "أحمد محمود",
            isInKind: true,
            donorId: DonorId,
            viewerId: DonorId,
            viewerRole: "GeneralUser");

        Assert.Equal("أحمد محمود", name);
    }

    [Fact]
    public void The_hakim_sees_the_real_name_even_when_anonymous()
    {
        var name = DonorVisibility.ResolveName(
            isAnonymous: true,
            donorName: "أحمد محمود",
            isInKind: false,
            donorId: DonorId,
            viewerId: null,
            viewerRole: "Hakim");

        Assert.Equal("أحمد محمود", name);
    }

    [Fact]
    public void A_visible_donation_shows_the_real_name_to_everyone()
    {
        var name = DonorVisibility.ResolveName(
            isAnonymous: false,
            donorName: "أحمد محمود",
            isInKind: true,
            donorId: DonorId,
            viewerId: Guid.NewGuid(),
            viewerRole: "GeneralUser");

        Assert.Equal("أحمد محمود", name);
    }
}
