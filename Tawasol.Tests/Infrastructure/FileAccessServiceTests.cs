using Microsoft.EntityFrameworkCore;
using Tawasol.Application.Common.Security;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Infrastructure.Persistence;
using Tawasol.Infrastructure.Services;
using Xunit;

namespace Tawasol.Tests.Infrastructure;

// مين يقدر يفتح ملف مرفوع: الإيصال لصاحبه والحكيم، وإثبات التعهد لصاحبه والباحث،
// وأي مسار مش مربوط بسجل معروف بيترفض.
public class FileAccessServiceTests
{
    private static readonly Guid DonorId = Guid.NewGuid();
    private static readonly Guid OtherDonorId = Guid.NewGuid();

    private static AppDbContext NewContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"file-access-{Guid.NewGuid()}")
            .Options;

        return new AppDbContext(options);
    }

    private static async Task<AppDbContext> ContextWithReceipt(string receiptUrl)
    {
        var context = NewContext();
        var donation = Donation.CreateFinancial(DonorId, 500m, proofPictureUrl: "/uploads/donations/proof.jpg", caseId: Guid.NewGuid());
        donation.SetReceipt(DonorId, receiptUrl, "application/pdf", DateTime.UtcNow);
        context.Donations.Add(donation);
        await context.SaveChangesAsync();
        return context;
    }

    private static async Task<AppDbContext> ContextWithPledgeProof(string proofUrl)
    {
        var context = NewContext();
        var pledge = new InKindDonation(DonorId, Guid.NewGuid(), ItemCondition.New, 2);
        pledge.Verify();
        pledge.SubmitProof(DonorId, proofUrl, DateTime.UtcNow);
        context.InKindDonations.Add(pledge);
        await context.SaveChangesAsync();
        return context;
    }

    [Fact]
    public async Task The_donor_can_read_their_own_receipt()
    {
        await using var context = await ContextWithReceipt("/uploads/receipts/a.pdf");

        var allowed = await new FileAccessService(context)
            .CanReadAsync("/uploads/receipts/a.pdf", DonorId, role: null);

        Assert.True(allowed);
    }

    [Fact]
    public async Task Another_donor_cannot_read_the_receipt()
    {
        await using var context = await ContextWithReceipt("/uploads/receipts/a.pdf");

        var allowed = await new FileAccessService(context)
            .CanReadAsync("/uploads/receipts/a.pdf", OtherDonorId, role: null);

        Assert.False(allowed);
    }

    [Fact]
    public async Task The_hakim_can_read_any_receipt()
    {
        await using var context = await ContextWithReceipt("/uploads/receipts/a.pdf");

        var allowed = await new FileAccessService(context)
            .CanReadAsync("/uploads/receipts/a.pdf", userId: null, role: CaseAccess.HakimRole);

        Assert.True(allowed);
    }

    [Fact]
    public async Task A_researcher_cannot_read_a_receipt()
    {
        await using var context = await ContextWithReceipt("/uploads/receipts/a.pdf");

        var allowed = await new FileAccessService(context)
            .CanReadAsync("/uploads/receipts/a.pdf", userId: Guid.NewGuid(), role: CaseAccess.ResearcherRole);

        Assert.False(allowed);
    }

    [Fact]
    public async Task The_path_is_accepted_with_or_without_the_uploads_prefix()
    {
        await using var context = await ContextWithReceipt("/uploads/receipts/a.pdf");

        var service = new FileAccessService(context);

        Assert.True(await service.CanReadAsync("receipts/a.pdf", DonorId, role: null));
        Assert.True(await service.CanReadAsync("/uploads/receipts/a.pdf", DonorId, role: null));
    }

    [Fact]
    public async Task The_donor_can_read_their_own_pledge_proof_photo()
    {
        await using var context = await ContextWithPledgeProof("/uploads/pledge-proofs/a.jpg");

        var allowed = await new FileAccessService(context)
            .CanReadAsync("/uploads/pledge-proofs/a.jpg", DonorId, role: null);

        Assert.True(allowed);
    }

    [Fact]
    public async Task Another_donor_cannot_read_the_pledge_proof_photo()
    {
        await using var context = await ContextWithPledgeProof("/uploads/pledge-proofs/a.jpg");

        var allowed = await new FileAccessService(context)
            .CanReadAsync("/uploads/pledge-proofs/a.jpg", OtherDonorId, role: null);

        Assert.False(allowed);
    }

    [Fact]
    public async Task A_researcher_can_read_a_pledge_proof_photo()
    {
        await using var context = await ContextWithPledgeProof("/uploads/pledge-proofs/a.jpg");

        var allowed = await new FileAccessService(context)
            .CanReadAsync("/uploads/pledge-proofs/a.jpg", Guid.NewGuid(), CaseAccess.ResearcherRole);

        Assert.True(allowed);
    }

    [Fact]
    public async Task The_donor_can_still_read_the_proof_picture_from_creation()
    {
        await using var context = await ContextWithReceipt("/uploads/receipts/a.pdf");

        var allowed = await new FileAccessService(context)
            .CanReadAsync("/uploads/donations/proof.jpg", DonorId, role: null);

        Assert.True(allowed);
    }

    [Fact]
    public async Task A_file_that_is_not_linked_to_any_record_is_refused()
    {
        await using var context = await ContextWithReceipt("/uploads/receipts/a.pdf");

        var allowed = await new FileAccessService(context)
            .CanReadAsync("/uploads/receipts/unknown.pdf", DonorId, role: null);

        Assert.False(allowed);
    }
}
