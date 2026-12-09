using System.Globalization;

namespace Tawasol.Application.Common.Settings;

/// <summary>
/// حدود رفع الملفات، ومكان واحد للأرقام اللي كانت متكررة في كل handler.
/// القسم في appsettings: Uploads
/// </summary>
public class UploadsOptions
{
    public const string SectionName = "Uploads";

    // سقف أعلى للقيم المقبولة، عشان غلطة في appsettings متبقاش سبب لقبول ملفات ضخمة
    public const long AbsoluteMaxBytes = 50L * 1024 * 1024;

    // الحجم اللي الموبايل بيحاول يوصله للصورة. الافتراضي: 300 كيلو
    public long ImageTargetBytes { get; set; } = 300L * 1024;

    // أقصى حجم مقبول للصورة على السيرفر. الافتراضي: 1.2 ميجا
    public long ImageMaxBytes { get; set; } = 1200L * 1024;

    // أقصى حجم مقبول لملف مش صورة (PDF). الافتراضي: 5 ميجا
    public long DocumentMaxBytes { get; set; } = 5L * 1024 * 1024;

    // أقصى عدد ملفات في الطلب الواحد. الافتراضي: 10
    public int MaxFilesPerRequest { get; set; } = 10;

    private static readonly string[] ImageExtensions = { ".jpg", ".jpeg", ".png" };

    public static bool IsImage(string extension) =>
        ImageExtensions.Contains(extension.ToLowerInvariant());

    // حد الملف حسب نوعه: الصور على ImageMaxBytes والباقي على DocumentMaxBytes
    public long MaxBytesFor(string extension) =>
        IsImage(extension) ? ImageMaxBytes : DocumentMaxBytes;

    // نص الحد للرسائل، بأرقام لاتينية: 300 كيلو، 1.2 ميجا، 5 ميجا
    public static string Describe(long bytes)
    {
        const long oneMb = 1024L * 1024;
        if (bytes >= oneMb)
            return (bytes / (double)oneMb).ToString("0.#", CultureInfo.InvariantCulture) + " ميجا";

        return Math.Max(1, bytes / 1024).ToString(CultureInfo.InvariantCulture) + " كيلو";
    }

    // رسالة موحدة لما ملف يعدي الحد المسموح
    public static string TooLargeMessage(string extension, long limit) =>
        IsImage(extension)
            ? $"أقصى حجم للصورة {Describe(limit)}."
            : $"أقصى حجم للملف {Describe(limit)}.";
}
