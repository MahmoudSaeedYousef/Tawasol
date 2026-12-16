namespace Tawasol.Application.DTOs.Admin;

// استثناء تجربة زي ما الحكيم بيشوفه: النوع والاسم ومعاينة ما
// بتكشفش البصمة ولا الرقم كامل (أول ٨ حروف من هاش الجهاز، أو
// رقم موبايل مقنّع للحساب).
public record TestExemptionDto(
    Guid Id,
    string Type,
    string Label,
    string Preview,
    DateTime CreatedAtUtc);

// حالة مفتاح قواعد حد المحاولات المؤقت عند الحكيم.
// Enabled = true (الافتراضي) يعني كل حدود المحاولات شغالة،
// وfalse يعني موقوفة مؤقتاً للكل لحد ما الحكيم يرجّعها.
public record RateLimitSettingsDto(bool Enabled);
