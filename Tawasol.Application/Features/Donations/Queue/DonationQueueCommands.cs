using MediatR;
using Tawasol.Application.DTOs.Donations;

namespace Tawasol.Application.Features.Donations.Queue;

public record DonationQueueOutcome(
    bool IsSuccess, string? Code, string Message,
    DonationQueueStatusDto? Status = null)
{
    public static DonationQueueOutcome Ok(DonationQueueStatusDto status) =>
        new(true, null, status.Message, status);
    public static DonationQueueOutcome Fail(string code, string message,
        DonationQueueStatusDto? status = null) => new(false, code, message, status);
}

public record JoinDonationQueueCommand(
    Guid CaseId, Guid? DonorId, string? GuestFingerprint,
    string? GuestDeviceHash, bool IsHakim = false,
    string? IdempotencyKey = null) : IRequest<DonationQueueOutcome>;

public record HeartbeatDonationQueueCommand(
    Guid CaseId, Guid QueueEntryId, Guid? DonorId,
    string? GuestDeviceHash) : IRequest<DonationQueueOutcome>;

public record LeaveDonationQueueCommand(
    Guid CaseId, Guid QueueEntryId, Guid? DonorId,
    string? GuestDeviceHash) : IRequest<DonationQueueOutcome>;

public record GetDonationQueueStatusQuery(
    Guid CaseId, Guid? DonorId = null, string? GuestDeviceHash = null,
    bool IsHakim = false) : IRequest<DonationQueueOutcome>;
