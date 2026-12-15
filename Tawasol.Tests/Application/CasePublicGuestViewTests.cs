using Tawasol.Application.DTOs.Cases;
using Xunit;

namespace Tawasol.Tests.Application;

// الشكل اللي الزائر بيشوفه: روابط الصور بقت على المسار العام المقيد بالحالة
// بدل /uploads المحمي، ومعاها المتعهد بيه والمتبقي وعدد المتبرعين والاستعجال.
// أي صورة مش عادية (PDF) لازم تختفي من القايمة دي.
public class CasePublicGuestViewTests
{
    private static readonly Guid CaseId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private static CaseAttachmentDto Attachment(string contentType, bool isDefault = false) => new()
    {
        Id = Guid.NewGuid(),
        Url = "/uploads/cases/file",
        FileName = "file",
        ContentType = contentType,
        IsDefault = isDefault
    };

    private static CaseResponseDto Source(params CaseAttachmentDto[] attachments) => new()
    {
        Id = CaseId,
        Title = "عملية قلب مفتوح",
        Description = "وصف",
        TargetAmount = 60_000m,
        CollectedAmount = 40_430m,
        PledgedAmount = 19_570m,
        RemainingToPledge = 0m,
        IsAwaitingConfirmation = true,
        Status = "Published",
        CaseType = "Medical",
        AttachmentUrls = attachments.Select(a => a.Url).ToList(),
        Attachments = attachments.ToList(),
        DonorsCount = 7,
        IsUrgent = true
    };

    private static CasePublicDto BaseDto(CaseResponseDto source) => new(
        source.Id,
        source.Title,
        source.Description,
        source.TargetAmount,
        source.CollectedAmount,
        source.Status,
        source.CaseType,
        DateTime.UtcNow,
        null,
        source.AttachmentUrls.ToList(),
        []);

    [Fact]
    public void Guest_image_urls_point_at_the_public_case_route()
    {
        var jpg = Attachment("image/jpeg");
        var png = Attachment("image/png");
        var source = Source(jpg, png);

        var guest = BaseDto(source).WithGuestView(source);

        Assert.Equal(2, guest.AttachmentUrls.Count);
        Assert.Equal($"/c/{CaseId}/images/{jpg.Id}", guest.AttachmentUrls[0]);
        Assert.Equal($"/c/{CaseId}/images/{png.Id}", guest.AttachmentUrls[1]);
        Assert.All(guest.AttachmentUrls, url => Assert.DoesNotContain("/uploads/", url));
    }

    [Fact]
    public void A_pdf_is_never_exposed_to_guests()
    {
        var pdf = Attachment("application/pdf", isDefault: true);
        var jpg = Attachment("image/jpeg");
        var source = Source(pdf, jpg);

        var guest = BaseDto(source).WithGuestView(source);

        Assert.Single(guest.AttachmentUrls);
        Assert.Equal($"/c/{CaseId}/images/{jpg.Id}", guest.AttachmentUrls[0]);
        // الافتراضي كان PDF، فبيتجاهل وياخد أول صورة
        Assert.Equal($"/c/{CaseId}/images/{jpg.Id}", guest.DefaultImageUrl);
    }

    [Fact]
    public void The_starred_image_is_the_default_one()
    {
        var first = Attachment("image/jpeg");
        var starred = Attachment("image/jpeg", isDefault: true);
        var source = Source(first, starred);

        var guest = BaseDto(source).WithGuestView(source);

        Assert.Equal($"/c/{CaseId}/images/{starred.Id}", guest.DefaultImageUrl);
    }

    [Fact]
    public void A_case_without_images_has_no_default_image()
    {
        var source = Source();

        var guest = BaseDto(source).WithGuestView(source);

        Assert.Empty(guest.AttachmentUrls);
        Assert.Null(guest.DefaultImageUrl);
    }

    [Fact]
    public void The_pledge_fields_and_donors_count_are_filled_for_guests()
    {
        var source = Source(Attachment("image/jpeg"));

        var guest = BaseDto(source).WithGuestView(source);

        Assert.Equal(19_570m, guest.PledgedAmount);
        // المتبقي من حساب الحالة: 60,000 - 40,430 محصّل - 19,570 متعهد = صفر
        Assert.Equal(0m, guest.RemainingToPledge);
        // المحصّل والمتعهد غطّوا الهدف: إعلان انتظار تأكيد الحكيم
        Assert.True(guest.IsAwaitingConfirmation);
        Assert.Equal(7, guest.DonorsCount);
        Assert.True(guest.IsUrgent);
    }

    [Fact]
    public void A_case_covered_by_pledges_announces_it_is_waiting_for_confirmation()
    {
        var source = Source(Attachment("image/jpeg"));
        source.PledgedAmount = 60_000m;

        var guest = BaseDto(source).WithGuestView(source);

        Assert.Equal(0m, guest.RemainingToPledge);
        Assert.True(guest.IsAwaitingConfirmation);
    }

    [Fact]
    public void A_fulfilled_case_is_not_announced_as_waiting_for_confirmation()
    {
        var source = Source(Attachment("image/jpeg"));
        source.PledgedAmount = 60_000m;
        source.IsAwaitingConfirmation = false;
        source.Status = "Fulfilled";

        var guest = BaseDto(source).WithGuestView(source);

        Assert.False(guest.IsAwaitingConfirmation);
    }

    [Fact]
    public void Remaining_never_goes_negative()
    {
        var source = Source();
        source.PledgedAmount = 70_000m;

        var guest = BaseDto(source).WithGuestView(source);

        Assert.Equal(0m, guest.RemainingToPledge);
    }
}
