using Tawasol.Application.DTOs.Admin;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Features.Admin.TestExemptions;

// تحويل استثناء التجربة لشكل العرض عند الحكيم: المعاينة ما
// بتكشفش بصمة الجهاز (أول ٨ حروف من الهاش بس) ولا رقم الحساب
// كامل (مقنّع)، فالقائمة نفسها مش مصدر تسريب.
public static class TestExemptionMapping
{
    public const string DeviceType = "device";
    public const string AccountType = "account";

    public static TestExemptionDto ToDto(TestExemption exemption, User? accountUser = null) =>
        new(
            exemption.Id,
            exemption.Type == TestExemptionType.Device ? DeviceType : AccountType,
            exemption.Label,
            Preview(exemption, accountUser),
            exemption.CreatedAtUtc);

    private static string Preview(TestExemption exemption, User? accountUser)
    {
        if (exemption.Type == TestExemptionType.Device)
        {
            var hash = exemption.DeviceFingerprintHash ?? string.Empty;
            return hash.Length <= 8 ? hash : hash[..8];
        }

        return MaskPhone(accountUser?.PhoneNumber)
            ?? (exemption.UserId?.ToString("N")[..8] ?? string.Empty);
    }

    // 010••••••78: أول ٣ وآخر رقمين بس، يكفي الحكيم يميّز الحساب
    public static string? MaskPhone(string? phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber)) return null;
        var digits = new string(phoneNumber.Where(char.IsDigit).ToArray());
        if (digits.Length < 7) return null;
        return $"{digits[..3]}••••••{digits[^2..]}";
    }
}
