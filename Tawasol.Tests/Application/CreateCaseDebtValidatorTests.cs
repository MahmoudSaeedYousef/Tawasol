using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Tawasol.Application.Common.Cases;
using Tawasol.Application.Features.Cases.Commands.CreateCase;
using Tawasol.Domain.Enums;
using Xunit;

namespace Tawasol.Tests.Application;

// حالة الغارمات بقت نوع حقيقي: اسم الدائن ورقم القضية وتاريخ الاستحقاق ومبلغ
// السداد وإثبات السداد، والمبلغ المطلوب مطابق لمبلغ المستند.
public class CreateCaseDebtValidatorTests
{
    private static Dictionary<string, string> ValidDetails() => new()
    {
        [CaseTypeFields.Debt.CreditorName] = "الحاج عبد الله للتجارة",
        [CaseTypeFields.Debt.CaseNumber] = "قضية 4421/2026",
        [CaseTypeFields.Debt.DueDate] = "2026-12-31",
        [CaseTypeFields.Debt.SettlementAmount] = "20000.00"
    };

    private static IFormFile ProofFile() =>
        new FormFile(new MemoryStream([1, 2, 3]), 0, 3, "proof", "proof.pdf");

    private static CreateCaseCommand DebtCommand(
        Dictionary<string, string>? details = null,
        List<IFormFile>? attachments = null,
        decimal targetAmount = 20000m) =>
        new()
        {
            Title = "حالة غارمات",
            Description = "وصف الحالة",
            CaseType = CaseItemType.DebtType,
            TargetAmount = targetAmount,
            ExtraDetailsJson = JsonSerializer.Serialize(details ?? ValidDetails()),
            EvidenceDocuments = attachments ?? [ProofFile()],
            BeneficiaryContact = "01000000000",
            BeneficiaryAddress = "زاوية البقلي",
            ConsentAcknowledged = true
        };

    private static bool IsValid(CreateCaseCommand command) =>
        new CreateCaseCommandValidator().Validate(command).IsValid;

    [Fact]
    public void A_complete_debt_case_passes()
    {
        Assert.True(IsValid(DebtCommand()));
    }

    [Fact]
    public void A_debt_case_without_the_creditor_name_is_refused()
    {
        var details = ValidDetails();
        details.Remove(CaseTypeFields.Debt.CreditorName);

        Assert.False(IsValid(DebtCommand(details)));
    }

    [Fact]
    public void A_debt_case_without_the_case_number_is_refused()
    {
        var details = ValidDetails();
        details.Remove(CaseTypeFields.Debt.CaseNumber);

        Assert.False(IsValid(DebtCommand(details)));
    }

    [Fact]
    public void A_debt_case_without_a_valid_due_date_is_refused()
    {
        var details = ValidDetails();
        details[CaseTypeFields.Debt.DueDate] = "مش تاريخ";

        Assert.False(IsValid(DebtCommand(details)));
    }

    [Fact]
    public void A_debt_case_without_the_settlement_amount_is_refused()
    {
        var details = ValidDetails();
        details.Remove(CaseTypeFields.Debt.SettlementAmount);

        Assert.False(IsValid(DebtCommand(details)));
    }

    [Fact]
    public void A_debt_case_whose_amount_does_not_match_the_document_is_refused()
    {
        Assert.False(IsValid(DebtCommand(targetAmount: 18000m)));
        Assert.False(IsValid(DebtCommand(targetAmount: 22000m)));
    }

    [Fact]
    public void A_debt_case_without_the_settlement_proof_is_refused()
    {
        Assert.False(IsValid(DebtCommand(attachments: [])));
    }
}
