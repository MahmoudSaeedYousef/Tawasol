namespace Tawasol.Domain.Entities;

// طريقة تحويل بيشوفها المتبرع في «كيف يعمل واصل»: النوع، الرقم، اسم المستلم،
// الترتيب، ومفتاح التشغيل. صف واحد لكل طريقة، وبتتعدّل من لوحة الإدارة من غير
// ديبلوي، عشان الرقم أو اسم المستلم يتغيّر من غير نسخة جديدة من التطبيق.
public class TransferMethod
{
    public Guid Id { get; private set; } = Guid.NewGuid();

    // نوع الطريقة: TransferMethodKinds (VodafoneCash / InstaPay / Wallet)
    public string Kind { get; private set; } = string.Empty;

    // الرقم اللي بيتحوّل عليه زي ما بيتعرض (نص عشان الأصفار البادئة)
    public string Number { get; private set; } = string.Empty;

    // اسم المستلم كما يظهر للمتبرع. فاضي معناها مفيش اسم بنعرضه.
    public string? RecipientName { get; private set; }

    // كلمة/تعليمة الملاحظة اللي المتبرع يكتبها في خانة ملاحظة التحويل لو
    // القناة بتطلبها. اختياري: فاضي معناها مفيش كلمة ملاحظة مطلوبة.
    public string? NoteInstruction { get; private set; }

    // رابط الدفع الجاهز اللي الحكيم يدخّله بنفسه (لإنستاباي رابط
    // ipn.eg الرسمي)، والزرار في شيت التبرع بيفتحه. اختياري: null
    // معناها مفيش زرار، والمتبرع بيحوّل يدوي بالرقم/اليوزرنيم.
    // الرابط ما بيتبنيش من اليوزرنيم أبداً.
    public string? PaymentLink { get; private set; }

    public bool IsEnabled { get; private set; } = true;

    // ترتيب العرض بين الطرق: الأصغر الأول
    public int DisplayOrder { get; private set; }

    public DateTime UpdatedAt { get; private set; } = DateTime.UtcNow;
    public Guid? UpdatedBy { get; private set; }

    private TransferMethod() { }

    public TransferMethod(string kind, string number, string? recipientName, int displayOrder, Guid? updatedBy = null,
        string? noteInstruction = null, string? paymentLink = null)
    {
        Kind = kind.Trim();
        Number = number.Trim();
        RecipientName = NormalizeName(recipientName);
        NoteInstruction = NormalizeName(noteInstruction);
        PaymentLink = NormalizeName(paymentLink);
        DisplayOrder = displayOrder;
        UpdatedBy = updatedBy;
        UpdatedAt = DateTime.UtcNow;
    }

    // تعديل بيانات الطريقة. التشغيل/الإيقاف ليه ميثود لوحده، عشان يبان في الكود
    // إن تغيير الرقم مش هو تغيير حالة.
    public void Update(string kind, string number, string? recipientName, int displayOrder, Guid? updatedBy,
        string? noteInstruction = null, string? paymentLink = null)
    {
        Kind = kind.Trim();
        Number = number.Trim();
        RecipientName = NormalizeName(recipientName);
        NoteInstruction = NormalizeName(noteInstruction);
        PaymentLink = NormalizeName(paymentLink);
        DisplayOrder = displayOrder;
        UpdatedBy = updatedBy;
        UpdatedAt = DateTime.UtcNow;
    }

    public void SetEnabled(bool enabled, Guid? updatedBy)
    {
        IsEnabled = enabled;
        UpdatedBy = updatedBy;
        UpdatedAt = DateTime.UtcNow;
    }

    private static string? NormalizeName(string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : name.Trim();
}

// الأنواع المعروفة. النوع بيتخزن نص عشان إضافة نوع جديد ما تحتاجش تغيير في
// الداتابيز، والتطبيق بيترجم المعروف وبسيب الباقي زي ما هو.
public static class TransferMethodKinds
{
    public const string VodafoneCash = "VodafoneCash";
    public const string InstaPay = "InstaPay";
    public const string Wallet = "Wallet";

    public static bool IsKnown(string? kind) =>
        kind is VodafoneCash or InstaPay or Wallet;
}
