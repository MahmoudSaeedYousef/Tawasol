using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Features.Donations.Commands.GuestDonate;

// تبرع ضيف من غير حساب. البصمة بتيجي من الـendpoint (هاش العنوان/الجهاز)،
// ومش بتتخزن كبيانات شخصية ولا بتظهر في أي رد.
public record GuestDonateCommand(Guid CaseId, decimal Amount, string? Fingerprint, string? IdempotencyKey = null,
    DonationPurpose Purpose = DonationPurpose.Sadaqa, Guid? TransferMethodId = null,
    Guid? QueueEntryId = null, bool AlreadyPaid = false, string? GuestDeviceHash = null)
    : IRequest<Result<GuestDonationResponseDto>>;
