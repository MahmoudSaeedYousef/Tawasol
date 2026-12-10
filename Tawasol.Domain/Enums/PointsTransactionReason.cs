namespace Tawasol.Domain.Enums;

// سبب إضافة النقاط: كل مصدر نقاط ليه سبب مسجل في السجل
public enum PointsTransactionReason
{
    // تسليم مؤكد: 10 نقاط لكل وحدة وصلت للمستفيد
    DeliveryConfirmed = 1,

    // تبرع مالي معتمد: نقطة لكل 10 جنيه
    FinancialDonationVerified = 2
}
