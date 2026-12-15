namespace Tawasol.Application.Common.Settings;

// القيم الافتراضية للإعدادات العامة: نفس القيم اللي كانت مكتوبة في التطبيق
// (support_contact.dart والـarb) قبل ما تتحول لإعدادات. بتتستخدم لو الصف مش
// موجود في الداتابيز، عشان الصفحة ما تفرغش أبداً.
public static class PublicSettingsDefaults
{
    public const string SupportWhatsAppNumber = "201033187700";
    public const string SupportWhatsAppDisplay = "01033187700";
    public const string VillageName = "زاوية البقلي";
    public const string CommitteeName = "لجنة زكاة زاوية البقلي";
}
