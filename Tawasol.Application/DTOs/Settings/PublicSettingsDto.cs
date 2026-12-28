namespace Tawasol.Application.DTOs.Settings;

// الإعدادات العامة اللي التطبيق بيقراها: التواصل والأسماء،
// وحالة استقبال بلاغات «بلّغ عن حالة» ومفتاح استقبال الشكاوى
// والاقتراحات (feedbackEnabled) عشان المداخل تختفي لما الحكيم
// يقفل الاستقبال مؤقتاً. مفيش فيها أي حاجة خاصة بمستخدم،
// فبتتقدم بلا auth.
public record PublicSettingsDto(
    string SupportWhatsAppNumber,
    string SupportWhatsAppDisplay,
    string VillageName,
    string CommitteeName,
    bool CaseReportsEnabled,
    bool FeedbackEnabled);
