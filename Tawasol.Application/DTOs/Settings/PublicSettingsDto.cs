namespace Tawasol.Application.DTOs.Settings;

// الإعدادات العامة اللي التطبيق بيقراها: التواصل والأسماء،
// ومفتاح استقبال الشكاوى والاقتراحات (feedbackEnabled) عشان
// العملاء يخفوا المدخل لو الحكيم قفله.
// مفيش فيها أي حاجة خاصة بمستخدم، فبتتقدم بلا auth.
public record PublicSettingsDto(
    string SupportWhatsAppNumber,
    string SupportWhatsAppDisplay,
    string VillageName,
    string CommitteeName,
    bool FeedbackEnabled);
