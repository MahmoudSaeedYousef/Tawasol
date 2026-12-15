namespace Tawasol.Application.DTOs.Settings;

// الإعدادات العامة اللي التطبيق بيقراها: التواصل والأسماء.
// مفيش فيها أي حاجة خاصة بمستخدم، فبتتقدم بلا auth.
public record PublicSettingsDto(
    string SupportWhatsAppNumber,
    string SupportWhatsAppDisplay,
    string VillageName,
    string CommitteeName);
