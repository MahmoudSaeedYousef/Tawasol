using Tawasol.Application.Common.Security;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Xunit;

namespace Tawasol.Tests.Domain;

// قفل تقارير البحث وتفاصيل المستفيد: الحكيم وصاحب الحالة والباحث
// المسؤول بس يشوفوها، وأي مستخدم عادي أو زائر بيستلم العرض العام بس.
// الاسم استثناء بقرار محمود: بيتبع HideName اللي الحكيم ضبطه.
public class CaseVisibilityTests
{
    private static readonly Guid OwnerId = Guid.NewGuid();
    private static readonly Guid ResearcherId = Guid.NewGuid();
    private static readonly Guid StrangerId = Guid.NewGuid();

    private static Case PublishedCaseWithReport()
    {
        var @case = new Case(
            "حالة منشورة", "وصف عام منشور", null, 5000,
            CaseItemType.HospitalityType, OwnerId,
            extraDetails: new Dictionary<string, string>
            {
                ["beneficiaryName"] = "اسم المستفيد",
                ["beneficiaryPhone"] = "01000000000",
                ["incomeSource"] = "دخل الأسرة",
                ["FileNumber"] = "MED-123",
                ["CreditorName"] = "اسم الدائن",
                ["CaseNumber"] = "CASE-9",
                ["relationToCase"] = "الأب",
                ["aidType"] = "علاج",
                ["familyMembers"] = "5",
                ["TreatmentType"] = "عملية",
                ["InvoiceAmount"] = "5000"
            });
        @case.SubmitResearch(new VerificationReport(
            @case.Id, ResearcherId, "ملاحظات ميدانية حساسة", false));
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    private static CaseResponseDto DtoFrom(Case @case) => new()
    {
        Id = @case.Id,
        Title = @case.Title,
        Description = @case.Description,
        CreatorName = "اسم مقدم الطلب",
        HideName = @case.HideName,
        HideContact = @case.HideContact,
        CompletionNote = "ملاحظة داخلية",
        ExtraDetails = new Dictionary<string, string>(@case.ExtraDetails),
        VerificationReports =
        [
            new ResearcherReportDto { AttachmentUrls = ["/uploads/reports/secret.jpg"] }
        ]
    };

    [Fact]
    public void A_registered_stranger_gets_no_reports_or_sensitive_details()
    {
        var @case = PublishedCaseWithReport();
        var dto = DtoFrom(@case);

        CaseVisibility.Apply(dto, @case, StrangerId, "GeneralUser");

        Assert.Empty(dto.VerificationReports);
        Assert.Null(dto.CompletionNote);
        // الحكيم ساب الاسم ظاهر (HideName مقفول افتراضياً) فبيظهر عادي
        Assert.Equal("اسم مقدم الطلب", dto.CreatorName);
        Assert.Equal("اسم المستفيد", dto.ExtraDetails["beneficiaryName"]);
        // التواصل والتفاصيل الحساسة محجوبة رغم ظهور الاسم
        Assert.DoesNotContain("beneficiaryPhone", dto.ExtraDetails.Keys);
        Assert.DoesNotContain("incomeSource", dto.ExtraDetails.Keys);
        Assert.DoesNotContain("FileNumber", dto.ExtraDetails.Keys);
        Assert.DoesNotContain("CreditorName", dto.ExtraDetails.Keys);
        Assert.DoesNotContain("CaseNumber", dto.ExtraDetails.Keys);
        Assert.DoesNotContain("relationToCase", dto.ExtraDetails.Keys);
        // العرض العام الآمن بيفضل زي ما هو
        Assert.Equal("علاج", dto.ExtraDetails["aidType"]);
        Assert.Equal("5", dto.ExtraDetails["familyMembers"]);
        Assert.Equal("عملية", dto.ExtraDetails["TreatmentType"]);
        Assert.Equal("5000", dto.ExtraDetails["InvoiceAmount"]);
    }

    [Fact]
    public void A_guest_gets_no_reports_or_sensitive_details()
    {
        var @case = PublishedCaseWithReport();
        var dto = DtoFrom(@case);

        CaseVisibility.Apply(dto, @case, null, null);

        Assert.Empty(dto.VerificationReports);
        // الاسم ظاهر لأن الحكيم سابه ظاهر، والتواصل محجوب برضه
        Assert.Equal("اسم المستفيد", dto.ExtraDetails["beneficiaryName"]);
        Assert.DoesNotContain("beneficiaryPhone", dto.ExtraDetails.Keys);
    }

    [Fact]
    public void Masking_applies_even_when_hide_flags_are_off()
    {
        // الافتراضي HideName/HideContact = false: الاسم يظهر باختيار
        // الحكيم، لكن التقارير والتواصل والتفاصيل الحساسة تفضل محجوبة
        var @case = PublishedCaseWithReport();
        Assert.False(@case.HideName);
        Assert.False(@case.HideContact);
        var dto = DtoFrom(@case);

        CaseVisibility.Apply(dto, @case, StrangerId, null);

        Assert.Empty(dto.VerificationReports);
        Assert.Equal("اسم مقدم الطلب", dto.CreatorName);
        Assert.Equal("اسم المستفيد", dto.ExtraDetails["beneficiaryName"]);
        Assert.DoesNotContain("beneficiaryPhone", dto.ExtraDetails.Keys);
        Assert.DoesNotContain("incomeSource", dto.ExtraDetails.Keys);
        Assert.DoesNotContain("FileNumber", dto.ExtraDetails.Keys);
    }

    [Fact]
    public void The_name_is_hidden_when_the_hakim_turns_hide_name_on()
    {
        // الحكيم فعّل إخفاء الاسم أثناء المراجعة، وساب HideContact مقفول:
        // الاسم يختفي، والتواصل محجوب برضه لأنه منفصل عن الاسم
        var @case = PublishedCaseWithReport();
        @case.SetVisibility(hideName: true, hideContact: false);
        var dto = DtoFrom(@case);

        CaseVisibility.Apply(dto, @case, StrangerId, "GeneralUser");

        Assert.Empty(dto.VerificationReports);
        Assert.Equal(string.Empty, dto.CreatorName);
        Assert.DoesNotContain("beneficiaryName", dto.ExtraDetails.Keys);
        Assert.DoesNotContain("beneficiaryPhone", dto.ExtraDetails.Keys);
        // العرض العام الآمن بيفضل زي ما هو
        Assert.Equal("علاج", dto.ExtraDetails["aidType"]);
    }

    [Theory]
    [InlineData("Hakim", null)]
    [InlineData(null, "owner")]
    [InlineData("Researcher", "author")]
    public void The_hakim_the_owner_and_the_report_author_keep_everything(
        string? role, string? who)
    {
        var @case = PublishedCaseWithReport();
        var dto = DtoFrom(@case);
        var viewerId = who == "owner" ? OwnerId
            : who == "author" ? ResearcherId
            : StrangerId;

        CaseVisibility.Apply(dto, @case, viewerId, role);

        Assert.Single(dto.VerificationReports);
        Assert.Equal("اسم المستفيد", dto.ExtraDetails["beneficiaryName"]);
        Assert.Equal("01000000000", dto.ExtraDetails["beneficiaryPhone"]);
        Assert.Equal("اسم مقدم الطلب", dto.CreatorName);
    }

    [Fact]
    public void An_unrelated_researcher_is_masked_on_a_published_case()
    {
        var @case = PublishedCaseWithReport();
        var dto = DtoFrom(@case);

        CaseVisibility.Apply(dto, @case, StrangerId, "Researcher");

        Assert.Empty(dto.VerificationReports);
        Assert.DoesNotContain("beneficiaryPhone", dto.ExtraDetails.Keys);
        // الاسم بس ظاهر لأن الحكيم سابه ظاهر
        Assert.Equal("اسم المستفيد", dto.ExtraDetails["beneficiaryName"]);
    }

    [Fact]
    public void A_researcher_sees_details_while_the_case_is_in_research()
    {
        var @case = new Case(
            "حالة بحث", "وصف", null, 1000,
            CaseItemType.Monetary, OwnerId,
            extraDetails: new Dictionary<string, string>
            {
                ["beneficiaryPhone"] = "01000000000"
            });
        @case.TransitionTo(CaseStatus.NeedsResearch);
        var dto = DtoFrom(@case);

        CaseVisibility.Apply(dto, @case, StrangerId, "Researcher");

        Assert.Equal("01000000000", dto.ExtraDetails["beneficiaryPhone"]);
    }

    [Fact]
    public void The_completion_note_is_removed_for_other_viewers()
    {
        var dto = new CaseResponseDto { CompletionNote = "ملاحظة داخلية للحكيم" };

        CaseVisibility.Mask(dto);

        Assert.Null(dto.CompletionNote);
        Assert.Empty(dto.VerificationReports);
    }
}
