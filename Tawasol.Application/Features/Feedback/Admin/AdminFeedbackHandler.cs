using MediatR;
using Tawasol.Application.Common.Feedback;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Feedback;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Feedback.Admin;

public class AdminFeedbackHandler(
    IFeedbackMessageRepository repository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService? caseUpdateService = null)
    : IRequestHandler<GetAdminFeedbackQuery, Result<List<FeedbackMessageDto>>>,
      IRequestHandler<UpdateFeedbackStatusCommand, Result<FeedbackMessageDto>>,
      IRequestHandler<GetFeedbackNewCountQuery, Result<int>>
{
    public const string Forbidden = "FORBIDDEN";
    public const string NotFound = "FEEDBACK_NOT_FOUND";
    public const string InvalidFilter = "FEEDBACK_INVALID_FILTER";
    public const string InvalidStatus = "FEEDBACK_INVALID_STATUS";

    private const string ForbiddenMessage = "رسائل الشكاوى والاقتراحات للحكيم بس.";

    public async Task<Result<List<FeedbackMessageDto>>> Handle(
        GetAdminFeedbackQuery request, CancellationToken ct)
    {
        if (!request.IsHakim)
            return Result<List<FeedbackMessageDto>>.Failure(Forbidden, ForbiddenMessage);

        FeedbackMessageStatus? status = null;
        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            if (!FeedbackValues.TryParseStatus(request.Status, out var parsedStatus))
                return Result<List<FeedbackMessageDto>>.Failure(
                    InvalidFilter, "حالة الرسالة مش معروفة.");
            status = parsedStatus;
        }

        FeedbackMessageType? type = null;
        if (!string.IsNullOrWhiteSpace(request.Type))
        {
            if (!FeedbackValues.TryParseType(request.Type, out var parsedType))
                return Result<List<FeedbackMessageDto>>.Failure(
                    InvalidFilter, "نوع الرسالة مش معروف.");
            type = parsedType;
        }

        var messages = await repository.GetForAdminAsync(status, type, ct);
        return Result<List<FeedbackMessageDto>>.Success(
            messages.Select(FeedbackMessageDto.From).ToList(),
            "تم جلب رسائل الشكاوى والاقتراحات.");
    }

    public async Task<Result<FeedbackMessageDto>> Handle(
        UpdateFeedbackStatusCommand request, CancellationToken ct)
    {
        if (!request.IsHakim)
            return Result<FeedbackMessageDto>.Failure(Forbidden, ForbiddenMessage);

        if (!FeedbackValues.TryParseStatus(request.Status, out var status))
            return Result<FeedbackMessageDto>.Failure(
                InvalidStatus, "اختار حالة صحيحة للرسالة.");

        var message = await repository.GetByIdAsync(request.Id, ct);
        if (message is null)
            return Result<FeedbackMessageDto>.Failure(
                NotFound, "الرسالة مش موجودة.");

        message.ChangeStatus(status, request.ActorId, DateTime.UtcNow);
        await unitOfWork.SaveChangesAsync(ct);

        if (caseUpdateService is not null)
            await caseUpdateService.NotifyFeedbackMessageStatusChangedAsync(
                message.Id, message.Status.ToString());

        return Result<FeedbackMessageDto>.Success(
            FeedbackMessageDto.From(message), "اتحدّثت حالة الرسالة.");
    }

    public async Task<Result<int>> Handle(
        GetFeedbackNewCountQuery request, CancellationToken ct)
    {
        if (!request.IsHakim)
            return Result<int>.Failure(Forbidden, ForbiddenMessage);

        var count = await repository.CountByStatusAsync(
            FeedbackMessageStatus.New, ct);
        return Result<int>.Success(count, "تم جلب عدد الرسائل الجديدة.");
    }
}
