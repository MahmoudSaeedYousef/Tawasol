using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Users;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Users.Queries.GetAccountDeletion;

// حالة طلب حذف الحساب القائم لصاحبه، أو 404 لو مفيش طلب.
public record GetAccountDeletionQuery(Guid UserId)
    : IRequest<Result<AccountDeletionStatusDto>>;

public class GetAccountDeletionQueryHandler(
    IAccountDeletionService accountDeletionService)
    : IRequestHandler<GetAccountDeletionQuery, Result<AccountDeletionStatusDto>>
{
    public Task<Result<AccountDeletionStatusDto>> Handle(
        GetAccountDeletionQuery request, CancellationToken ct) =>
        accountDeletionService.GetAsync(request.UserId, ct);
}
