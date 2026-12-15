namespace Tawasol.Application.DTOs.Donations;

// حالة طابور دفع حالة، عقد ثابت مع الموبايل (camelCase):
// QueueRequired عند باقي ٢٥٪ أو أقل، State: open/active/waiting/
// expired/left/completed/awaiting_confirmation/case_completed،
// Position رقمك (١ = عليه الدور) وPeopleAhead كام قدامك،
// ExpiresAtUtc نهاية دورك من غير تمديد، CanRegisterAlreadyPaid
// لعرض اختيار «أتممت الدفع بالفعل». مفيش هويات لحد تاني.
public record DonationQueueStatusDto(
    Guid CaseId,
    bool QueueRequired,
    bool ControlsLocked,
    string State,
    Guid? QueueEntryId,
    int? Position,
    int PeopleAhead,
    bool IsActive,
    DateTime? ExpiresAtUtc,
    int TurnSecondsRemaining,
    decimal TargetAmount,
    decimal RemainingAmount,
    int QueueLength,
    bool HasActiveDonor,
    DateTime? ActiveExpiresAtUtc,
    bool IsAwaitingConfirmation,
    bool IsCompleted,
    Guid? SuggestedCaseId,
    string? SuggestedCaseTitle,
    bool CanRegisterAlreadyPaid,
    string Message,
    string TemporaryPaymentNotice);

// بث SignalR المجهول عند أي تغيير في الطابور
public record DonationQueueChangedDto(
    Guid CaseId,
    string Reason,
    bool QueueRequired,
    decimal TargetAmount,
    decimal RemainingAmount,
    int QueueLength,
    bool HasActiveDonor,
    DateTime? ActiveExpiresAtUtc,
    bool IsAwaitingConfirmation,
    bool IsCompleted,
    Guid? SuggestedCaseId,
    string? SuggestedCaseTitle,
    string Message,
    string TemporaryPaymentNotice);
