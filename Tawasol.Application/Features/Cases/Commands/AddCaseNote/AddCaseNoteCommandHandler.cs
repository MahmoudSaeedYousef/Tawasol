using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Cases.Commands.AddCaseNote;

public class AddCaseNoteCommandHandler(
    ICaseRepository caseRepository,
    ICaseEventCollector caseEventCollector,
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService? caseUpdateService = null)
    : IRequestHandler<AddCaseNoteCommand, Result<CaseTimelineEventDto>>
{
    // أكواد أخطاء ثابتة، عشان الـendpoint يحوّلها لرموز HTTP واضحة
    public const string CaseNotFound = "CASE_NOT_FOUND";
    public const string EmptyNote = "EMPTY_NOTE";
    public const string NoteTooLong = "NOTE_TOO_LONG";

    // عمود Summary في CaseEvents بيشيل 512 حرف، فبنحدد سقف أقل بهامش
    public const int MaxNoteLength = 500;

    public async Task<Result<CaseTimelineEventDto>> Handle(AddCaseNoteCommand request, CancellationToken ct)
    {
        var note = request.Note?.Trim();

        if (string.IsNullOrEmpty(note))
            return Result<CaseTimelineEventDto>.Failure(EmptyNote, "نص الملاحظة مطلوب.");

        if (note.Length > MaxNoteLength)
            return Result<CaseTimelineEventDto>.Failure(
                NoteTooLong, $"الملاحظة أطول من {MaxNoteLength} حرف.");

        var @case = await caseRepository.GetByIdAsync(request.CaseId, ct);
        if (@case == null)
            return Result<CaseTimelineEventDto>.Failure(CaseNotFound, "الحالة غير موجودة.");

        // الحدث بيتجمع في الكوليكتور وبيتحفظ في نفس الـSaveChanges، والفاعل
        // بيتحط من التوكن وقت الحفظ زي باقي أحداث الحالة.
        var noteEvent = new CaseEvent(
            @case.Id,
            CaseEventTypes.NoteAdded,
            note,
            entityType: CaseEventEntities.Case,
            entityId: @case.Id);

        caseEventCollector.Add(noteEvent);

        await unitOfWork.SaveChangesAsync(ct);

        // ملحوظة داخلية: إشارة لتايم لاين الحالة عند الحكيم
        // والباحث بس، ونص الملحوظة ما يطلعش في الحدث
        if (caseUpdateService is not null)
            await caseUpdateService.NotifyCaseChangedAsync(
                @case.Id, "NoteAdded", includePublic: false);

        // الاسم وقت القراءة: بيتجاب من المستخدمين، فمش متخزن على الحدث
        string? actorName = null;
        if (noteEvent.ActorId.HasValue)
        {
            var actor = await userRepository.GetByIdAsync(noteEvent.ActorId.Value, ct);
            actorName = actor?.FullName;
        }

        return Result<CaseTimelineEventDto>.Success(new CaseTimelineEventDto(
            noteEvent.Id,
            noteEvent.OccurredAt,
            noteEvent.EventType,
            noteEvent.ActorId,
            actorName,
            noteEvent.ActorRole,
            noteEvent.FromStatus,
            noteEvent.ToStatus,
            noteEvent.EntityType,
            noteEvent.EntityId,
            noteEvent.Summary,
            noteEvent.Data));
    }
}
