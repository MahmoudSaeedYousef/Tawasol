namespace Tawasol.Application.DTOs.Donations;

/// <summary>
/// رصيد خزنة واحدة وإجمالي الداخل والخارج من سجل الحركات.
/// Category بييجي بالاسم زي ما هو في الـ enum: ZakatFund / SadaqaFund / OperationsFund / CasesFund / GeneralFund / EmergencyFund
/// </summary>
public class WalletBalanceDto
{
    public string Category { get; set; } = string.Empty;
    public decimal Balance { get; set; }
    public decimal TotalIn { get; set; }
    public decimal TotalOut { get; set; }
}

/// <summary>
/// تقرير الخزاين للحكيم: كل خزنة لوحدها، والزكاة منفصلة عن التشغيل،
/// ومعاها تفصيل التبرعات المؤكدة بالغرض.
/// </summary>
public class FundsReportDto
{
    public List<WalletBalanceDto> Wallets { get; set; } = [];

    public decimal ZakatBalance { get; set; }
    public decimal SadaqaBalance { get; set; }
    public decimal OperationsBalance { get; set; }
    public decimal CasesBalance { get; set; }
    public decimal TotalBalance { get; set; }

    /// <summary>التبرعات المؤكدة بالغرض (٤ عناصر بالترتيب زي ملخص المستخدم).</summary>
    public List<DonationPurposeSummaryDto> DonationsByPurpose { get; set; } = [];
}
