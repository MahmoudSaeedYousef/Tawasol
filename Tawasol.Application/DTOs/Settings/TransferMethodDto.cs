namespace Tawasol.Application.DTOs.Settings;

// طريقة تحويل زي ما التطبيق بيستقبلها. النوع نص (VodafoneCash / InstaPay / Wallet)
// والرقم نص، والاتنين جزء من العقد مع الموبايل. لإنستاباي الرقم ممكن يكون
// يوزرنيم/IPA بحروف و@ و. و-، مش أرقام بس. NoteInstruction كلمة/تعليمة
// الملاحظة الاختيارية اللي المتبرع يكتبها في ملاحظة التحويل لو موجودة.
// PaymentLink رابط الدفع الاختياري اللي الحكيم دخّله (لإنستاباي
// https://ipn.eg/...)، وnull معناها مفيش زرار فتح في شيت التبرع.
public record TransferMethodDto(
    Guid Id,
    string Kind,
    string Number,
    string? RecipientName,
    int DisplayOrder,
    bool IsEnabled,
    string? NoteInstruction = null,
    string? PaymentLink = null);
