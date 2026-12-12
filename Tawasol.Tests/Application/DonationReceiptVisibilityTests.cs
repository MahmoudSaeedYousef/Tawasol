using AutoMapper;
using Tawasol.Application.Common.Security;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Application.Mappings;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Xunit;

namespace Tawasol.Tests.Application;

// الإيصال لازم يوصل للحكيم في شاشة مراجعة الحالة (تبرعات الحالة نفسها،
// مش طابور التبرعات المعلقة بس)، وميظهرش لحد تاني.
public class DonationReceiptVisibilityTests
{
    private static readonly IMapper Mapper = new MapperConfiguration(cfg => cfg.AddProfile<CaseMappingProfile>()).CreateMapper();

    private static Donation DonationWithReceipt() =>
        new(Guid.NewGuid(), 500m, null, Guid.NewGuid());

    [Fact]
    public void The_receipt_fields_are_mapped_to_the_case_donation_dto()
    {
        var donation = DonationWithReceipt();
        donation.SetReceipt(donation.DonorId!.Value, "/uploads/receipts/abc.jpg", "image/jpeg", DateTime.UtcNow);

        var dto = Mapper.Map<DonationDto>(donation);

        Assert.Equal("/uploads/receipts/abc.jpg", dto.ReceiptUrl);
        Assert.Equal("image/jpeg", dto.ReceiptContentType);
    }

    [Fact]
    public void The_hakim_sees_the_receipt_in_the_case_details()
    {
        var dto = CaseWithOneReceipt();

        CaseVisibility.HideReceipts(dto, CaseAccess.HakimRole);

        Assert.Equal("/uploads/receipts/abc.jpg", dto.Donations[0].ReceiptUrl);
        Assert.Equal("image/jpeg", dto.Donations[0].ReceiptContentType);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(CaseAccess.ResearcherRole)]
    public void Everyone_else_gets_no_receipt_link(string? role)
    {
        var dto = CaseWithOneReceipt();

        CaseVisibility.HideReceipts(dto, role);

        Assert.Null(dto.Donations[0].ReceiptUrl);
        Assert.Null(dto.Donations[0].ReceiptContentType);
    }

    // القواعد القديمة اللي لسه صحيحة: طابور المراجعة وسجل المتبرع فيهم الإيصال
    [Fact]
    public void The_review_queue_and_the_donor_history_still_carry_the_receipt()
    {
        Assert.NotNull(typeof(Tawasol.Application.DTOs.Donations.PendingDonationDto).GetProperty("ReceiptUrl"));
        Assert.NotNull(typeof(Tawasol.Application.DTOs.Donations.PendingDonationDto).GetProperty("ReceiptContentType"));
        Assert.NotNull(typeof(Tawasol.Application.DTOs.Donations.DonationHistoryDto).GetProperty("ReceiptUrl"));
    }

    private static CaseResponseDto CaseWithOneReceipt() => new()
    {
        Id = Guid.NewGuid(),
        Title = "عملية قلب",
        Donations =
        [
            new DonationDto
            {
                Id = Guid.NewGuid(),
                ReceiptUrl = "/uploads/receipts/abc.jpg",
                ReceiptContentType = "image/jpeg",
                Status = DonationStatus.Pending,
                Amount = 500m
            }
        ]
    };
}
