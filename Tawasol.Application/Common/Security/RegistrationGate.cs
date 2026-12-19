using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Common.Security;

// بوابة موافقة الحكيم على التسجيل (ملحق قرار 2، 2026-12-19):
// الحساب المنتظر يتصفح ويتبرع كضيف بس. إنشاء حالة وتعهد عيني
// وتبرع مالي مسجل مقفولين لحد الموافقة، والفرض هنا في الباك إند
// مش في الواجهة بس.
public static class RegistrationGate
{
    public const string PendingCode = "REGISTRATION_PENDING";
    public const string RejectedCode = "REGISTRATION_REJECTED";

    public const string PendingMessage =
        "حسابك لسه مستني موافقة الحكيم. لحد ما يوافق تقدر تتصفح وتتبرع كضيف.";
    public const string RejectedMessage =
        "طلب تسجيلك ما اتوافقش عليه. كلّم الحكيم لو شايف إن ده غلط.";

    // null = معتمد ويعدي. غير كده كود ورسالة جاهزين للرد.
    public static (string Code, string Message)? Block(User? user)
    {
        if (user is null || user.IsRegistrationApproved)
            return null;

        return user.RegistrationStatus == UserRegistrationStatus.Rejected
            ? (RejectedCode, RejectedMessage)
            : (PendingCode, PendingMessage);
    }
}
