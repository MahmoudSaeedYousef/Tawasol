using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Common.Donations;

// قناة الدفع اللي المتبرع اختارها قبل التحويل: اختيارية في العقد عشان
// العملاء القدام ما يتكسروش، لكن لو اتبعتت لازم تكون موجودة ومفعّلة،
// وإلا التبرع بيترفض بدل ما يتسجل على قناة مقفولة أو مش موجودة.
public static class TransferMethodSelection
{
    public const string InvalidError = "TRANSFER_METHOD_INVALID";
    public const string InvalidMessage = "قناة الدفع المختارة مش متاحة. اختار قناة تانية وحاول تاني.";

    // (null, null) = مفيش اختيار قناة أصلاً (عميل قديم)، وده مقبول.
    // Error مش فاضي = اتبعتت قناة مش موجودة أو معطلة، والتبرع يترفض.
    public static async Task<(TransferMethod? Method, string? Error)> ResolveAsync(
        ITransferMethodRepository? repository, Guid? transferMethodId, CancellationToken ct)
    {
        if (transferMethodId is null || transferMethodId.Value == Guid.Empty)
            return (null, null);

        if (repository is null)
            return (null, InvalidError);

        var method = await repository.GetByIdAsync(transferMethodId.Value, ct);
        if (method is null || !method.IsEnabled)
            return (null, InvalidError);

        return (method, null);
    }
}
