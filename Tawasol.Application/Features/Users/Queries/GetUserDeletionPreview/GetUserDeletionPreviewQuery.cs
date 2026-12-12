using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Users;

namespace Tawasol.Application.Features.Users.Queries.GetUserDeletionPreview;

// معاينة حذف مستخدم: بتحسب اللي هيتمسح من غير ما تمسح حاجة
public record GetUserDeletionPreviewQuery(Guid UserId)
    : IRequest<Result<UserDeletionPreviewDto>>;
