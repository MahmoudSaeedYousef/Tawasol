using System.Text.Json;
using AutoMapper;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Moq;
using Tawasol.Application.Common.Behaviors;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.Common.Uploads;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Application.Features.Cases.Commands.CreateCase;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Application.Mappings;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Infrastructure.Persistence;
using Tawasol.Infrastructure.Services;
using Xunit;

namespace Tawasol.Tests.Application;

// المرحلة الأولى من تحسين إضافة حالة (قرارات محمود 2026-12-16):
// مستندات الإثبات منفصلة ومحجوبة، تحقق ما يتجاوزش، أخطاء 400،
// إقرار وتواصل وعنوان إجباريان، وحدود إنشاء وتنظيف ملفات يتيمة.
public class CreateCasePhase1Tests
{
    private static IFormFile File(string name = "photo.jpg", int length = 3) =>
        new FormFile(new MemoryStream(new byte[length]), 0, length, "file", name);

    private static CreateCaseCommand ValidCommand() => new()
    {
        Title = "حالة محتاجة مساعدة",
        Description = "وصف الحالة",
        TargetAmount = 10_000m,
        CaseType = CaseItemType.Monetary,
        BeneficiaryContact = "01000000000",
        BeneficiaryAddress = "زاوية البقلي، بجوار المسجد",
        ConsentAcknowledged = true
    };

    private static bool IsValid(CreateCaseCommand command) =>
        new CreateCaseCommandValidator().Validate(command).IsValid;

    // ---------- التحقق: نوع ومبلغ وبنود ----------

    [Theory]
    [InlineData(0)]
    [InlineData(99)]
    [InlineData(-1)]
    public void A_fake_case_type_is_refused(int caseType)
    {
        var command = ValidCommand();
        command.CaseType = (CaseItemType)caseType;

        Assert.False(IsValid(command));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.001)]
    [InlineData(0.5)]
    [InlineData(500_001)]
    [InlineData(100.123)]
    public void A_bad_target_amount_is_refused(decimal amount)
    {
        var command = ValidCommand();
        command.TargetAmount = amount;

        Assert.False(IsValid(command));
    }

    [Fact]
    public void The_max_target_amount_passes()
    {
        var command = ValidCommand();
        command.TargetAmount = 500_000m;

        Assert.True(IsValid(command));
    }

    [Fact]
    public void A_monetary_case_with_items_is_refused()
    {
        var command = ValidCommand();
        command.CaseItemsJson = JsonSerializer.Serialize(
            new[] { new CaseItemRequest("بطانية", 2, 300m) });

        Assert.False(IsValid(command));
    }

    [Fact]
    public void A_physical_case_without_items_is_refused()
    {
        var command = ValidCommand();
        command.CaseType = CaseItemType.PhysicalItem;
        command.TargetAmount = 0;

        Assert.False(IsValid(command));
    }

    [Fact]
    public void A_physical_case_with_a_target_amount_is_refused()
    {
        var command = ValidCommand();
        command.CaseType = CaseItemType.PhysicalItem;
        command.CaseItemsJson = JsonSerializer.Serialize(
            new[] { new CaseItemRequest("بطانية", 2, 300m) });

        Assert.False(IsValid(command));
    }

    [Fact]
    public void A_complete_physical_case_passes()
    {
        var command = ValidCommand();
        command.CaseType = CaseItemType.PhysicalItem;
        command.TargetAmount = 0;
        command.CaseItemsJson = JsonSerializer.Serialize(
            new[] { new CaseItemRequest("بطانية", 2, 300m) });

        Assert.True(IsValid(command));
    }

    [Fact]
    public void A_long_item_name_is_refused_instead_of_crashing_the_save()
    {
        var command = ValidCommand();
        command.CaseType = CaseItemType.PhysicalItem;
        command.TargetAmount = 0;
        command.CaseItemsJson = JsonSerializer.Serialize(
            new[] { new CaseItemRequest(new string('ب', 201), 1, 0m) });

        Assert.False(IsValid(command));
    }

    [Fact]
    public void Too_many_items_are_refused()
    {
        var command = ValidCommand();
        command.CaseType = CaseItemType.PhysicalItem;
        command.TargetAmount = 0;
        command.CaseItemsJson = JsonSerializer.Serialize(
            Enumerable.Range(0, 51).Select(i => new CaseItemRequest($"بند {i}", 1, 0m)));

        Assert.False(IsValid(command));
    }

    [Fact]
    public void A_long_title_and_description_are_refused()
    {
        var command = ValidCommand();
        command.Title = new string('ع', 201);
        Assert.False(IsValid(command));

        command = ValidCommand();
        command.Description = new string('و', 4001);
        Assert.False(IsValid(command));
    }

    // ---------- التحقق: JSON ومفاتيح ومفتاح تكرار ----------

    [Theory]
    [InlineData("{مش JSON")]
    [InlineData("[1,2,3]")]
    [InlineData("{\"familyMembers\":5}")]
    public void Malformed_extra_details_json_is_refused(string json)
    {
        var command = ValidCommand();
        command.ExtraDetailsJson = json;

        Assert.False(IsValid(command));
    }

    [Fact]
    public void Malformed_case_items_json_is_refused()
    {
        var command = ValidCommand();
        command.CaseType = CaseItemType.PhysicalItem;
        command.TargetAmount = 0;
        command.CaseItemsJson = "[{";

        Assert.False(IsValid(command));
    }

    [Fact]
    public void An_unknown_extra_details_key_is_refused()
    {
        var command = ValidCommand();
        command.ExtraDetailsJson = "{\"nationalId\":\"12345678901234\"}";

        Assert.False(IsValid(command));
    }

    [Fact]
    public void Removed_income_and_housing_keys_do_not_block_creation()
    {
        // بتتشال قبل الحفظ بدل ما ترفض الطلب، لحد ما الموبايل يشيلها
        var command = ValidCommand();
        command.ExtraDetailsJson = "{\"incomeSource\":\"\",\"housingStatus\":\"\"}";

        Assert.True(IsValid(command));
    }

    [Fact]
    public void A_bad_idempotency_key_is_refused_by_validation()
    {
        var command = ValidCommand();
        command.IdempotencyKey = "bad key with spaces!";

        Assert.False(IsValid(command));
    }

    // ---------- التحقق: إقرار وتواصل وعنوان وملفات ----------

    [Fact]
    public void Missing_consent_is_refused()
    {
        var command = ValidCommand();
        command.ConsentAcknowledged = false;

        var result = new CreateCaseCommandValidator().Validate(command);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorMessage.Contains("موافقة المستفيد"));
    }

    [Fact]
    public void Missing_contact_or_address_is_refused()
    {
        var command = ValidCommand();
        command.BeneficiaryContact = "  ";
        Assert.False(IsValid(command));

        command = ValidCommand();
        command.BeneficiaryAddress = null;
        Assert.False(IsValid(command));
    }

    [Fact]
    public void An_empty_file_is_refused()
    {
        var command = ValidCommand();
        command.DisplayImages = [File(length: 0)];

        Assert.False(IsValid(command));
    }

    [Fact]
    public void More_than_ten_files_in_total_are_refused()
    {
        var command = ValidCommand();
        command.DisplayImages = Enumerable.Range(0, 6).Select(_ => File()).ToList();
        command.EvidenceDocuments = Enumerable.Range(0, 5).Select(_ => File("doc.pdf")).ToList();

        Assert.False(IsValid(command));
    }

    [Fact]
    public void A_medical_case_with_only_a_display_image_is_refused()
    {
        var command = ValidCommand();
        command.CaseType = CaseItemType.HospitalityType;
        command.ExtraDetailsJson = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["HospitalName"] = "مستشفى",
            ["TreatmentType"] = "جراحة",
            ["FileNumber"] = "MF-1",
            ["InvoiceAmount"] = "10000"
        });
        command.DisplayImages = [File()];

        Assert.False(IsValid(command));

        // ونفس الحالة بمستند إثبات تعدي
        command.EvidenceDocuments = [File("invoice.pdf")];
        Assert.True(IsValid(command));
    }

    // ---------- أخطاء التحقق 400 مش 500 ----------

    [Fact]
    public async Task Validation_failures_throw_the_application_exception_the_middleware_maps_to_400()
    {
        var behavior = new ValidationBehavior<CreateCaseCommand, Result<CaseResponseDto>>(
            [new CreateCaseCommandValidator()]);
        var command = ValidCommand();
        command.ConsentAcknowledged = false;

        var exception = await Assert.ThrowsAsync<
            Tawasol.Application.Common.Exceptions.ValidationException>(
            () => behavior.Handle(command, () => Task.FromResult(
                Result<CaseResponseDto>.Success(new CaseResponseDto())), CancellationToken.None));

        Assert.Contains(exception.Errors.Values.SelectMany(v => v),
            message => message.Contains("موافقة المستفيد"));
    }

    // ---------- الـhandler: حدود وتصنيف وتنظيف ----------

    private sealed record Harness(
        CreateCaseCommandHandler Handler,
        Mock<ICaseRepository> Cases,
        Mock<IFileService> Files,
        Mock<IUnitOfWork> UnitOfWork,
        User User);

    // الدور الافتراضي باحث: في المرحلة الأولى الإنشاء للجنة بس
    // (PhaseOneCaseCreationPolicy)، والاختبارات دي بتختبر حدود
    // وتصنيف وبوابة هوية لسه شغالة تحت الغطا.
    private static Harness Build(
        string role = "Researcher", int openCases = 0, string identity = "verified")
    {
        var user = new User("مقدم الحالة", "01000000000");
        var users = new Mock<IUserRepository>();
        users.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => id == user.Id ? user : null);
        users.Setup(r => r.GetRolesAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<string> { role });

        // بوابة الهوية زي ما هي: المؤكدة تعدي، والمعلقة تتحفظ مستنية،
        // والمرفوضة تتمنع. الضيف بيملأ الفورم بس، والإرسال بعد الدخول.
        if (identity is "verified" or "pending" or "rejected")
            user.SubmitIdentity("/uploads/identity/a.jpg", "image/jpeg", DateTime.UtcNow);
        if (identity == "verified")
            user.ReviewIdentity(true, null, Guid.NewGuid(), DateTime.UtcNow);
        if (identity == "rejected")
            user.ReviewIdentity(false, "الصورة مش واضحة", Guid.NewGuid(), DateTime.UtcNow);

        var cases = new Mock<ICaseRepository>();
        cases.Setup(r => r.AddAsync(It.IsAny<Case>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        cases.Setup(r => r.CountOpenByCreatorAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(openCases);

        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var mapper = new Mock<IMapper>();
        mapper.Setup(m => m.Map<CaseResponseDto>(It.IsAny<object>())).Returns(new CaseResponseDto());

        var files = new Mock<IFileService>();

        var handler = new CreateCaseCommandHandler(
            cases.Object, unitOfWork.Object, mapper.Object, files.Object,
            Mock.Of<ICaseUpdateService>(), users.Object);

        return new Harness(handler, cases, files, unitOfWork, user);
    }

    // حد الـ3 حالات للمستخدم العادي لسه موجود في الـhandler، بس
    // في المرحلة الأولى المستخدم العادي مبيوصلوش أصلاً (بوابة
    // اللجنة بس قبله) والباحث والحكيم مستثنيان من الحد، فمفيش
    // فاعل يقدر يختبره دلوقتي. يرجع يشتغل لما تتفتح الإضافة.
    [Fact(Skip = "Phase one: case creation is staff-only, so the general-user open-case limit is unreachable until creation reopens.")]
    public async Task A_user_with_three_open_cases_cannot_create_another()
    {
        var harness = Build(role: "GeneralUser", openCases: 3);
        var command = ValidCommand();
        command.CreatedBy = harness.User.Id;

        var result = await harness.Handler.Handle(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(CreateCaseCommandHandler.OpenCaseLimit, result.Errors!);
        harness.Cases.Verify(
            r => r.AddAsync(It.IsAny<Case>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_researcher_is_not_blocked_by_the_open_case_limit()
    {
        var harness = Build(role: "Researcher", openCases: 9);
        var command = ValidCommand();
        command.CreatedBy = harness.User.Id;

        var result = await harness.Handler.Handle(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Files_are_saved_classified_and_contact_is_stored()
    {
        var harness = Build();
        Case? saved = null;
        harness.Cases.Setup(r => r.AddAsync(It.IsAny<Case>(), It.IsAny<CancellationToken>()))
            .Callback<Case, CancellationToken>((c, _) => saved = c)
            .Returns(Task.CompletedTask);
        harness.Files.Setup(f => f.SaveSniffedFileAsync(
                It.IsAny<Stream>(), "photo.jpg", "cases", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SavedFile("/uploads/cases/display.jpg", "image/jpeg"));
        harness.Files.Setup(f => f.SaveSniffedFileAsync(
                It.IsAny<Stream>(), "invoice.pdf", "cases", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SavedFile("/uploads/cases/evidence.pdf", "application/pdf"));

        var command = ValidCommand();
        command.CreatedBy = harness.User.Id;
        command.DisplayImages = [File("photo.jpg")];
        command.EvidenceDocuments = [File("invoice.pdf")];
        command.ExtraDetailsJson = "{\"beneficiaryName\":\"الاسم\",\"incomeSource\":\"دخل\",\"housingStatus\":\"إيجار\"}";

        var result = await harness.Handler.Handle(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotNull(saved);
        Assert.Equal("01000000000", saved!.BeneficiaryContact);
        Assert.Equal("زاوية البقلي، بجوار المسجد", saved.BeneficiaryAddress);
        Assert.True(saved.ConsentAcknowledged);
        Assert.Equal(CaseAttachmentKind.Display,
            saved.Attachments.Single(a => a.FilePath.EndsWith("display.jpg")).Kind);
        Assert.Equal(CaseAttachmentKind.Evidence,
            saved.Attachments.Single(a => a.FilePath.EndsWith("evidence.pdf")).Kind);
        // مصدر الدخل وحالة السكن ما اتحفظوش أصلاً
        Assert.False(saved.ExtraDetails.ContainsKey("incomeSource"));
        Assert.False(saved.ExtraDetails.ContainsKey("housingStatus"));
        Assert.Equal("الاسم", saved.ExtraDetails["beneficiaryName"]);
    }

    [Fact]
    public async Task A_pdf_as_a_display_image_is_refused_and_the_file_is_cleaned()
    {
        var harness = Build();
        harness.Files.Setup(f => f.SaveSniffedFileAsync(
                It.IsAny<Stream>(), It.IsAny<string>(), "cases", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SavedFile("/uploads/cases/doc.pdf", "application/pdf"));

        var command = ValidCommand();
        command.CreatedBy = harness.User.Id;
        command.DisplayImages = [File("doc.pdf")];

        var exception = await Assert.ThrowsAsync<DomainException>(
            () => harness.Handler.Handle(command, CancellationToken.None));

        Assert.Contains("صور العرض", exception.Message);
        harness.Files.Verify(f => f.DeleteFile("/uploads/cases/doc.pdf"), Times.Once);
    }

    [Fact]
    public async Task A_failure_after_writing_a_file_deletes_the_orphan()
    {
        var harness = Build();
        var call = 0;
        harness.Files.Setup(f => f.SaveSniffedFileAsync(
                It.IsAny<Stream>(), It.IsAny<string>(), "cases", It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                call++;
                return call == 1
                    ? Task.FromResult(new SavedFile("/uploads/cases/first.jpg", "image/jpeg"))
                    : Task.FromException<SavedFile>(new DomainException("Unsupported file content"));
            });

        var command = ValidCommand();
        command.CreatedBy = harness.User.Id;
        command.DisplayImages = [File("one.jpg"), File("two.jpg")];

        var exception = await Assert.ThrowsAsync<DomainException>(
            () => harness.Handler.Handle(command, CancellationToken.None));

        // الرسالة عربية، والملف الأول اليتيم اتمسح
        Assert.Equal(UploadErrors.UnknownContent, exception.Message);
        harness.Files.Verify(f => f.DeleteFile("/uploads/cases/first.jpg"), Times.Once);
    }

    [Fact]
    public async Task A_save_failure_deletes_written_files()
    {
        var harness = Build();
        harness.Files.Setup(f => f.SaveSniffedFileAsync(
                It.IsAny<Stream>(), It.IsAny<string>(), "cases", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SavedFile("/uploads/cases/first.jpg", "image/jpeg"));
        harness.UnitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("db down"));

        var command = ValidCommand();
        command.CreatedBy = harness.User.Id;
        command.DisplayImages = [File("one.jpg")];

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Handler.Handle(command, CancellationToken.None));

        harness.Files.Verify(f => f.DeleteFile("/uploads/cases/first.jpg"), Times.Once);
    }

    // ---------- بوابة الهوية ما اتضعفتش ----------

    [Fact]
    public async Task A_rejected_identity_cannot_create_a_case()
    {
        var harness = Build(identity: "rejected");
        var command = ValidCommand();
        command.CreatedBy = harness.User.Id;

        var result = await harness.Handler.Handle(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(CreateCaseCommandHandler.IdentityRejected, result.Errors!);
        harness.Cases.Verify(
            r => r.AddAsync(It.IsAny<Case>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("pending")]
    [InlineData("none")]
    public async Task An_unverified_identity_case_is_held_not_published(string identity)
    {
        var harness = Build(identity: identity);
        Case? saved = null;
        harness.Cases.Setup(r => r.AddAsync(It.IsAny<Case>(), It.IsAny<CancellationToken>()))
            .Callback<Case, CancellationToken>((c, _) => saved = c)
            .Returns(Task.CompletedTask);
        var command = ValidCommand();
        command.CreatedBy = harness.User.Id;

        var result = await harness.Handler.Handle(command, CancellationToken.None);

        // بتتحفظ معلّقة على تأكيد الهوية: صاحبها والحكيم بس، مش منشورة
        Assert.True(result.IsSuccess);
        Assert.NotNull(saved);
        Assert.True(saved!.IsAwaitingIdentity);
        Assert.Equal(CaseStatus.Pending, saved.Status);
    }

    [Fact]
    public async Task An_unknown_creator_cannot_create_a_case()
    {
        // الإنشاء من غير حساب مسجل مرفوض أصلاً من الـendpoint
        // (RequireAuthorization)، وهنا صاحب طلب مش موجود بيترفض كمان.
        var harness = Build();
        var command = ValidCommand();
        command.CreatedBy = Guid.NewGuid();

        var result = await harness.Handler.Handle(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Contains(CreateCaseCommandHandler.RequesterNotFound, result.Errors!);
        harness.Cases.Verify(
            r => r.AddAsync(It.IsAny<Case>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ---------- خصوصية المستندات في العرض والغلاف ----------

    private static readonly IMapper Mapper =
        new MapperConfiguration(cfg => cfg.AddProfile<CaseMappingProfile>()).CreateMapper();

    private static Case PublishedCaseWithEvidence(Guid ownerId, Guid? researcherId = null)
    {
        var @case = new Case(
            "حالة طبية", "وصف", null, 10_000m, CaseItemType.HospitalityType, ownerId,
            extraDetails: new Dictionary<string, string>
            {
                ["beneficiaryName"] = "اسم المستفيد",
                ["incomeSource"] = "دخل قديم",
                ["housingStatus"] = "إيجار قديم"
            },
            beneficiaryContact: "01000000000",
            beneficiaryAddress: "زاوية البقلي",
            consentAcknowledged: true);
        @case.AddAttachment("invoice.jpg", "/uploads/cases/invoice.jpg", "image/jpeg",
            CaseAttachmentKind.Evidence);
        @case.AddAttachment("photo.jpg", "/uploads/cases/photo.jpg", "image/jpeg",
            CaseAttachmentKind.Display);
        if (researcherId.HasValue)
            @case.SubmitResearch(new VerificationReport(@case.Id, researcherId.Value, "تقرير", false));
        @case.TransitionTo(CaseStatus.Published);
        return @case;
    }

    [Theory]
    [InlineData(null, null)]                 // زائر
    [InlineData("GeneralUser", null)]        // متبرع/مستخدم عادي
    [InlineData("Researcher", null)]         // باحث مالوش علاقة بحالة منشورة
    public void Evidence_and_contact_never_reach_the_public(string? role, string? _)
    {
        var ownerId = Guid.NewGuid();
        var @case = PublishedCaseWithEvidence(ownerId);
        var dto = Mapper.Map<CaseResponseDto>(@case);

        CaseVisibility.Apply(dto, @case, Guid.NewGuid(), role);

        Assert.Single(dto.Attachments);
        Assert.Equal("Display", dto.Attachments[0].Kind);
        Assert.Equal(["/uploads/cases/photo.jpg"], dto.AttachmentUrls);
        Assert.Equal("/uploads/cases/photo.jpg", dto.DefaultImageUrl);
        Assert.Null(dto.BeneficiaryContact);
        Assert.Null(dto.BeneficiaryAddress);
        Assert.False(dto.ConsentAcknowledged);
        Assert.False(dto.ExtraDetails.ContainsKey("incomeSource"));
        Assert.False(dto.ExtraDetails.ContainsKey("housingStatus"));
        // الاسم ظاهر افتراضياً بقرار محمود: ما اتغيرش
        Assert.Equal("اسم المستفيد", dto.ExtraDetails["beneficiaryName"]);
    }

    [Fact]
    public void Owner_responsible_researcher_and_hakim_see_the_evidence()
    {
        var ownerId = Guid.NewGuid();
        var researcherId = Guid.NewGuid();
        var @case = PublishedCaseWithEvidence(ownerId, researcherId);

        foreach (var (viewerId, role) in new (Guid?, string?)[]
        {
            (ownerId, "GeneralUser"),
            (researcherId, "Researcher"),
            (Guid.NewGuid(), "Hakim")
        })
        {
            var dto = Mapper.Map<CaseResponseDto>(@case);
            CaseVisibility.Apply(dto, @case, viewerId, role);

            Assert.Equal(2, dto.Attachments.Count);
            Assert.Contains(dto.Attachments, a => a.Kind == "Evidence");
            // روابط العرض العامة ما فيهاش المستند حتى للمختصين
            Assert.Equal(["/uploads/cases/photo.jpg"], dto.AttachmentUrls);
            Assert.Equal("01000000000", dto.BeneficiaryContact);
            Assert.Equal("زاوية البقلي", dto.BeneficiaryAddress);
            Assert.True(dto.ConsentAcknowledged);
            // المحذوف ما بيظهرش حتى للمختصين
            Assert.False(dto.ExtraDetails.ContainsKey("incomeSource"));
        }
    }

    [Fact]
    public void A_case_with_only_evidence_has_no_cover()
    {
        var @case = new Case("طبية", "وصف", null, 1000m,
            CaseItemType.HospitalityType, Guid.NewGuid());
        @case.AddAttachment("invoice.jpg", "/uploads/cases/invoice.jpg", "image/jpeg",
            CaseAttachmentKind.Evidence);

        var dto = Mapper.Map<CaseResponseDto>(@case);

        Assert.Null(dto.DefaultImageUrl);
        Assert.Empty(dto.AttachmentUrls);
        Assert.Null(@case.ResolveDefaultAttachment());
    }

    [Fact]
    public void Evidence_cannot_become_the_default_and_reclassifying_clears_the_cover()
    {
        var @case = new Case("حالة", "وصف", null, 1000m,
            CaseItemType.Monetary, Guid.NewGuid());
        @case.AddAttachment("photo.jpg", "/uploads/cases/photo.jpg", "image/jpeg",
            CaseAttachmentKind.Display);
        @case.AddAttachment("doc.jpg", "/uploads/cases/doc.jpg", "image/jpeg",
            CaseAttachmentKind.Evidence);
        GiveDistinctIds(@case);

        var displayId = @case.Attachments.Single(a => a.IsDisplay).Id;
        var evidenceId = @case.Attachments.Single(a => a.IsEvidence).Id;

        Assert.Throws<DomainException>(() => @case.SetDefaultAttachment(evidenceId));

        @case.SetDefaultAttachment(displayId);
        Assert.Equal(displayId, @case.ResolveDefaultAttachment()!.Id);

        // إعادة تصنيف الغلاف لمستند بتلغي الغلاف فوراً
        Assert.True(@case.SetAttachmentKind(displayId, CaseAttachmentKind.Evidence));
        Assert.Null(@case.ResolveDefaultAttachment());
        Assert.DoesNotContain(@case.Attachments, a => a.IsDefault);
    }

    [Fact]
    public void The_guest_view_excludes_evidence_images()
    {
        var ownerId = Guid.NewGuid();
        var @case = PublishedCaseWithEvidence(ownerId);
        GiveDistinctIds(@case);
        var dto = Mapper.Map<CaseResponseDto>(@case);
        CaseVisibility.Apply(dto, @case, null, null);

        var guest = new CasePublicDto(
            dto.Id, dto.Title, dto.Description, dto.TargetAmount, dto.CollectedAmount,
            dto.Status, dto.CaseType, dto.CreatedAt, null, dto.AttachmentUrls, [])
            .WithGuestView(dto);

        var displayId = @case.Attachments.Single(a => a.IsDisplay).Id;
        var evidenceId = @case.Attachments.Single(a => a.IsEvidence).Id;
        Assert.Equal([$"/c/{dto.Id}/images/{displayId}"], guest.AttachmentUrls);
        Assert.Equal($"/c/{dto.Id}/images/{displayId}", guest.DefaultImageUrl);
        Assert.DoesNotContain(guest.AttachmentUrls, url => url.Contains(evidenceId.ToString()));
    }

    private static void GiveDistinctIds(Case @case)
    {
        var idSetter = typeof(CaseAttachment)
            .GetProperty(nameof(CaseAttachment.Id))!
            .GetSetMethod(nonPublic: true)!;
        foreach (var attachment in @case.Attachments)
            idSetter.Invoke(attachment, [Guid.NewGuid()]);
    }

    // ---------- خصوصية المستندات في تقديم الملفات ----------

    [Fact]
    public async Task Evidence_files_are_only_readable_by_owner_responsible_researcher_and_hakim()
    {
        var ownerId = Guid.NewGuid();
        var researcherId = Guid.NewGuid();
        var published = PublishedCaseWithEvidence(ownerId, researcherId);

        var pending = new Case("حالة جديدة", "وصف", null, 1000m,
            CaseItemType.HospitalityType, ownerId);
        pending.AddAttachment("invoice.pdf", "/uploads/cases/pending-invoice.pdf",
            "application/pdf", CaseAttachmentKind.Evidence);

        await using var context = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase($"tawasol-evidence-{Guid.NewGuid()}")
                .Options);
        context.Cases.AddRange(published, pending);
        await context.SaveChangesAsync();

        var files = new FileAccessService(context);
        const string evidence = "/uploads/cases/invoice.jpg";
        const string display = "/uploads/cases/photo.jpg";

        // صورة العرض على حالة منشورة: أي حد
        Assert.True(await files.CanReadAsync(display, null, null));
        Assert.True(await files.CanReadAsync(display, Guid.NewGuid(), "GeneralUser"));

        // المستند: لا زائر ولا متبرع ولا باحث مالوش علاقة
        Assert.False(await files.CanReadAsync(evidence, null, null));
        Assert.False(await files.CanReadAsync(evidence, Guid.NewGuid(), "GeneralUser"));
        Assert.False(await files.CanReadAsync(evidence, Guid.NewGuid(), "Researcher"));

        // صاحب الحالة والباحث المسؤول (صاحب التقرير) والحكيم
        Assert.True(await files.CanReadAsync(evidence, ownerId, "GeneralUser"));
        Assert.True(await files.CanReadAsync(evidence, researcherId, "Researcher"));
        Assert.True(await files.CanReadAsync(evidence, Guid.NewGuid(), "Hakim"));

        // حالة لسه في مراحل البحث: الباحث المسؤول عنها بيشوف مستندها
        Assert.True(await files.CanReadAsync(
            "/uploads/cases/pending-invoice.pdf", Guid.NewGuid(), "Researcher"));
        Assert.False(await files.CanReadAsync(
            "/uploads/cases/pending-invoice.pdf", Guid.NewGuid(), "GeneralUser"));
    }
}
