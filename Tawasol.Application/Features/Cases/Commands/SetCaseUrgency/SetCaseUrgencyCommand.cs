using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Cases.Commands.SetCaseUrgency;

/// <summary>
/// تحويل الحالة لمستعجلة أو إلغاء استعجالها من شاشة تفاصيل الحالة.
/// الحكيم بس اللي بيستخدمها (الصلاحية متظبطة على الـ endpoint).
/// </summary>
public record SetCaseUrgencyCommand(Guid CaseId, bool IsUrgent, Guid UpdatedBy) : IRequest<Result<bool>>;
