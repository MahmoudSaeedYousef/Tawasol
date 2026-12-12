using System.Security.Cryptography;
using System.Text;

namespace Tawasol.Application.Common.Security;

// بصمة تقنية لتبرع الضيف: هاش من عنوان الشبكة ومعرّف الجهاز (لو الموبايل بعته).
// مش بيانات شخصية، ومبتظهرش في أي رد ولا في أي شاشة، وبتستخدم بس لسقف
// التبرعات اليومي ومنع التكرار من نفس الجهاز.
public static class GuestFingerprint
{
    // بصمة الجهاز لوحده (من غير العنوان): بتتخزن مع تبرع الضيف عشان صاحب الجهاز
    // يقدر يشوف تبرعاته في «أثري» حتى لو عنوان الشبكة اتغير (شبكة الموبايل
    // بتغيّر العنوان كتير). نفس الطبيعة التقنية: هاش، ومش بيظهر في أي رد.
    public static string? ComputeDevice(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return null;

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(deviceId.Trim()));

        return Convert.ToHexString(hash);
    }

    public static string? Compute(string? ipAddress, string? deviceId)
    {
        var hasIp = !string.IsNullOrWhiteSpace(ipAddress);
        var hasDevice = !string.IsNullOrWhiteSpace(deviceId);

        if (!hasIp && !hasDevice) return null;

        var source = $"{ipAddress?.Trim()}|{deviceId?.Trim()}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(source));

        return Convert.ToHexString(hash);
    }
}
