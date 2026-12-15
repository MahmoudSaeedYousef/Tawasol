using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Common.Donations;

// قناة الدفع إجبارية في كل تبرع/تعهد مالي (مسجل أو ضيف، على حالة أو عام):
// من غير قناة الطلب بيترفض، والقناة المبعوتة لازم تكون موجودة ومفعّلة،
// وإلا التبرع بيترفض بدل ما يتسجل من غير قناة أو على قناة مقفولة.
public static class TransferMethodSelection
{
    public const string RequiredError = "TRANSFER_METHOD_REQUIRED";
    public const string RequiredMessage = "اختار قناة الدفع الأول عشان نكمّل التبرع.";
    public const string InvalidError = "TRANSFER_METHOD_INVALID";
    public const string InvalidMessage = "قناة الدفع المختارة مش متاحة. اختار قناة تانية وحاول تاني.";

    public static string MessageFor(string error) =>
        error == RequiredError ? RequiredMessage : InvalidMessage;

    // Error فاضي = قناة موجودة ومفعّلة وجاهزة تتسجل لقطتها على التبرع.
    public static async Task<(TransferMethod? Method, string? Error)> ResolveAsync(
        ITransferMethodRepository? repository, Guid? transferMethodId, CancellationToken ct)
    {
        if (transferMethodId is null || transferMethodId.Value == Guid.Empty)
            return (null, RequiredError);

        if (repository is null)
            return (null, InvalidError);

        var method = await repository.GetByIdAsync(transferMethodId.Value, ct);
        if (method is null || !method.IsEnabled)
            return (null, InvalidError);

        return (method, null);
    }
}
