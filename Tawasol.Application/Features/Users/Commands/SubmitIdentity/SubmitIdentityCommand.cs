using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Users;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;

namespace Tawasol.Application.Features.Users.Commands.SubmitIdentity;

// رفع صورة البطاقة: للمستخدم المسجل بس، والصورة بتتربط بحسابه.
// من NotSubmitted أو بعد رفض؛ المستني للمراجعة أو المؤكد مايقدروش يستبدلوا.
public record SubmitIdentityCommand(Guid UserId, FileModel Image)
    : IRequest<Result<SubmitIdentityResponseDto>>;
