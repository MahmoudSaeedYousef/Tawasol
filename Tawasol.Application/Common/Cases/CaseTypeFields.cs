namespace Tawasol.Application.Common.Cases;

// أسماء حقول الأنواع الخاصة جوه ExtraDetails. دي أسماء ثابتة بيتفق عليها
// الموبايل والباك اند، فمتحركش من غير ما الاتنين يتغيروا مع بعض.
// كل القيم نصوص، والمبالغ أرقام كنص (مثال: "1500.00")، والتاريخ ISO (مثال: "2026-12-31").
public static class CaseTypeFields
{
    // الحالة الطبية (CaseItemType.HospitalityType)
    public static class Medical
    {
        // اسم المستشفى (كان موجود قبل كده)
        public const string HospitalName = "HospitalName";

        // نوع العلاج
        public const string TreatmentType = "TreatmentType";

        // رقم الملف
        public const string FileNumber = "FileNumber";

        // مبلغ الفاتورة أو الروشتة
        public const string InvoiceAmount = "InvoiceAmount";
    }

    // حالة الغارمات (CaseItemType.DebtType)
    public static class Debt
    {
        // اسم الدائن (كان موجود قبل كده)
        public const string CreditorName = "CreditorName";

        // رقم القضية أو الملف
        public const string CaseNumber = "CaseNumber";

        // تاريخ الاستحقاق (ISO: yyyy-MM-dd)
        public const string DueDate = "DueDate";

        // مبلغ السداد المطلوب في المستند
        public const string SettlementAmount = "SettlementAmount";
    }
}
