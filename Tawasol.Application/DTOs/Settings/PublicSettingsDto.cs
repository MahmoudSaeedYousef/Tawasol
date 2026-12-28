namespace Tawasol.Application.DTOs.Settings;

// الإعدادات العامة اللي التطبيق بيقراها: التواصل والأسماء،
// وحالة استقبال بلاغات «بلّغ عن حالة» عشان مدخل البلاغ يختفي
// لما الحكيم يقفل الاستقبال مؤقتاً. مفيش فيها أي حاجة خاصة
// بمستخدم، فبتتقدم بلا auth.
public record PublicSettingsDto(
    string SupportWhatsAppNumber,
    string SupportWhatsAppDisplay,
    string VillageName,
    string CommitteeName,
    bool CaseReportsEnabled);
