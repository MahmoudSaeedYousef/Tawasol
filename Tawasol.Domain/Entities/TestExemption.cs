using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;

namespace Tawasol.Domain.Entities;

// استثناء تجربة معتمد من الحكيم: جهاز أو حساب يتجاوز حدود محاولات
// التبرع (٥/ساعة و١٠/يوم وحد طابور الدفع ورفع الإيصال) عشان صاحب
// المنصة يقدر يجرّب من غير ما النظام يوقفه، وحدود باقي الناس زي
// ما هي. القائمة دي بتتدار من الحكيم بس، ومفيش أي جهاز أو حساب
// مكتوب في الكود: اللي مش في الجدول ده مش مستثنى.
//
// بصمة الجهاز بتتخزن مهشّمة (SHA-256، نفس GuestFingerprint.
// ComputeDevice اللي السقف اليومي بيستخدمه)، فالقيمة الخام اللي
// الموبايل بيبعتها في X-Device-Id ما بتتخزنش ولا بتظهر في أي رد،
// والمعاينة اللي الحكيم بيشوفها أول ٨ حروف من الهاش بس.
public class TestExemption
{
    public Guid Id { get; private set; }
    public TestExemptionType Type { get; private set; }

    // اسم يعرّف الاستثناء للحكيم (جهازي الأساسي، حساب التجربة...)
    public string Label { get; private set; } = string.Empty;

    // هاش بصمة الجهاز (نوع Device بس)، ٦٤ حرف hex من SHA-256
    public string? DeviceFingerprintHash { get; private set; }

    // الحساب المستثنى (نوع Account بس)
    public Guid? UserId { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    // مين ضاف الاستثناء (حكيم)، للمراجعة. من غير FK عشان حذف
    // حساب الحكيم ما يمسحش سجل الإضافة.
    public Guid? CreatedByUserId { get; private set; }

    private TestExemption() { }

    public static TestExemption ForDevice(
        string label, string deviceFingerprintHash, Guid? createdByUserId)
    {
        if (string.IsNullOrWhiteSpace(deviceFingerprintHash))
            throw new DomainException("بصمة الجهاز مطلوبة لاستثناء جهاز.");

        return new TestExemption
        {
            Id = Guid.NewGuid(),
            Type = TestExemptionType.Device,
            Label = NormalizeLabel(label, "جهاز تجربة"),
            DeviceFingerprintHash = deviceFingerprintHash.Trim().ToUpperInvariant(),
            UserId = null,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = createdByUserId
        };
    }

    public static TestExemption ForAccount(
        string label, Guid userId, Guid? createdByUserId)
    {
        if (userId == Guid.Empty)
            throw new DomainException("الحساب مطلوب لاستثناء حساب.");

        return new TestExemption
        {
            Id = Guid.NewGuid(),
            Type = TestExemptionType.Account,
            Label = NormalizeLabel(label, "حساب تجربة"),
            DeviceFingerprintHash = null,
            UserId = userId,
            CreatedAtUtc = DateTime.UtcNow,
            CreatedByUserId = createdByUserId
        };
    }

    private static string NormalizeLabel(string? label, string fallback)
    {
        var trimmed = label?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return fallback;
        return trimmed.Length > 100 ? trimmed[..100] : trimmed;
    }
}
