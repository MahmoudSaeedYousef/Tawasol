using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Cases.Commands.SetCasePublish;

/// <summary>
/// إيقاف نشر حالة منشورة أو إرجاعها تظهر للناس من شاشة تفاصيل الحالة.
/// إيقاف النشر مش حالة جديدة: الـ Status بيفضل Published، والعمود IsPublished بيتغير.
/// الحكيم بس اللي بيستخدمها (الصلاحية متظبطة على الـ endpoint).
/// </summary>
public record SetCasePublishCommand(Guid CaseId, bool IsPublished, Guid UpdatedBy) : IRequest<Result<bool>>;
