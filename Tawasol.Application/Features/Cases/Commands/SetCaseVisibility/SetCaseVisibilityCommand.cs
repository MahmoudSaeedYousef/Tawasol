using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Cases.Commands.SetCaseVisibility;

/// <summary>
/// حجب اسم المستفيد و/أو بيانات التواصل عن المستخدم العادي والزائر.
/// الحكيم بس اللي بيستخدمها (الصلاحية متظبطة على الـ endpoint).
/// </summary>
public record SetCaseVisibilityCommand(
    Guid CaseId,
    bool HideName,
    bool HideContact,
    Guid UpdatedBy) : IRequest<Result<bool>>;
