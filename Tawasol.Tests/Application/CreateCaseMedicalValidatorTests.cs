using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Tawasol.Application.Common.Cases;
using Tawasol.Application.Features.Cases.Commands.CreateCase;
using Tawasol.Domain.Enums;
using Xunit;

namespace Tawasol.Tests.Application;

// الحالة الطبية بقت نوع حقيقي: حقول إجبارية في ExtraDetails، ومرفق الفاتورة،
// والمبلغ المطلوب ما يزيدش عن مبلغ الفاتورة.
public class CreateCaseMedicalValidatorTests
{
    private static Dictionary<string, string> ValidDetails() => new()
    {
        [CaseTypeFields.Medical.HospitalName] = "مستشفى المنوفية العام",
        [CaseTypeFields.Medical.TreatmentType] = "جراحة عظام",
        [CaseTypeFields.Medical.FileNumber] = "MF-2026-118",
        [CaseTypeFields.Medical.InvoiceAmount] = "1500.00"
    };

    private static IFormFile InvoiceFile() =>
        new FormFile(new MemoryStream([1, 2, 3]), 0, 3, "invoice", "invoice.pdf");

    private static CreateCaseCommand MedicalCommand(
        Dictionary<string, string>? details = null,
        List<IFormFile>? attachments = null,
        decimal targetAmount = 1500m) =>
        new()
        {
            Title = "حالة طبية",
            Description = "وصف الحالة",
            CaseType = CaseItemType.HospitalityType,
            TargetAmount = targetAmount,
            ExtraDetailsJson = JsonSerializer.Serialize(details ?? ValidDetails()),
            EvidenceDocuments = attachments ?? [InvoiceFile()],
            BeneficiaryContact = "01000000000",
            BeneficiaryAddress = "زاوية البقلي",
            ConsentAcknowledged = true
        };

    private static bool IsValid(CreateCaseCommand command) =>
        new CreateCaseCommandValidator().Validate(command).IsValid;

    [Fact]
    public void A_complete_medical_case_passes()
    {
        Assert.True(IsValid(MedicalCommand()));
    }

    [Fact]
    public void A_medical_case_without_the_treatment_type_is_refused()
    {
        var details = ValidDetails();
        details.Remove(CaseTypeFields.Medical.TreatmentType);

        Assert.False(IsValid(MedicalCommand(details)));
    }

    [Fact]
    public void A_medical_case_without_the_file_number_is_refused()
    {
        var details = ValidDetails();
        details.Remove(CaseTypeFields.Medical.FileNumber);

        Assert.False(IsValid(MedicalCommand(details)));
    }

    [Fact]
    public void A_medical_case_without_the_invoice_amount_is_refused()
    {
        var details = ValidDetails();
        details.Remove(CaseTypeFields.Medical.InvoiceAmount);

        Assert.False(IsValid(MedicalCommand(details)));
    }

    [Fact]
    public void A_medical_case_with_an_invoice_amount_that_is_not_a_number_is_refused()
    {
        var details = ValidDetails();
        details[CaseTypeFields.Medical.InvoiceAmount] = "ألف وخمسمية";

        Assert.False(IsValid(MedicalCommand(details)));
    }

    [Fact]
    public void A_medical_case_asking_for_more_than_the_invoice_is_refused()
    {
        Assert.False(IsValid(MedicalCommand(targetAmount: 2000m)));
    }

    [Fact]
    public void A_medical_case_without_the_invoice_attachment_is_refused()
    {
        Assert.False(IsValid(MedicalCommand(attachments: [])));
    }
}
