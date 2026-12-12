using System.Security.Cryptography;
using System.Text;

namespace Tawasol.Application.Common.Security;

// بصمة تقنية لتبرع الضيف: هاش من عنوان الشبكة ومعرّف الجهاز (لو الموبايل بعته).
// مش بيانات شخصية، ومبتظهرش في أي رد ولا في أي شاشة، وبتستخدم بس لسقف
// التبرعات اليومي ومنع التكرار من نفس الجهاز.
public static class GuestFingerprint
{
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
