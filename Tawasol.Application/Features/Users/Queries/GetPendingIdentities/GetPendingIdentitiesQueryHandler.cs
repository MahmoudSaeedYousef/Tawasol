using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Users;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Users.Queries.GetPendingIdentities;

public class GetPendingIdentitiesQueryHandler(IUserRepository userRepository)
    : IRequestHandler<GetPendingIdentitiesQuery, Result<List<PendingIdentityDto>>>
{
    public async Task<Result<List<PendingIdentityDto>>> Handle(GetPendingIdentitiesQuery request, CancellationToken ct)
    {
        var users = await userRepository.GetByStatusAsync(UserIdentityStatus.Pending, ct);

        // الأقدم الأول: اللي مستني أطول وقت يتراجع الأول
        var dtos = users
            .OrderBy(u => u.IdentitySubmittedAt ?? DateTime.MinValue)
            .Select(u => new PendingIdentityDto(
                u.Id,
                u.FullName,
                u.PhoneNumber ?? string.Empty,
                u.IdentityImageUrl,
                u.IdentityImageContentType,
                u.IdentitySubmittedAt))
            .ToList();

        return Result<List<PendingIdentityDto>>.Success(dtos);
    }
}
