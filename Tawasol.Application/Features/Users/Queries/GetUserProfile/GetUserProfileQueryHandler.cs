using System.Collections.Generic;
using System.Linq;
using MediatR;
using Microsoft.Extensions.Configuration;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.DTOs.Users;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Users.Queries.GetUserProfile
{
    public class GetUserProfileQueryHandler(
        IUserRepository userRepository,
        IDonationRepository donationRepository,
        ITransactionRepository transactionRepository,
        IConfiguration configuration)
        : IRequestHandler<GetUserProfileQuery, Result<UserProfileDto>>
    {
        public async Task<Result<UserProfileDto>> Handle(GetUserProfileQuery request, CancellationToken ct)
        {
            var user = await userRepository.GetByIdAsync(request.UserId, ct);
            if (user == null) return Result<UserProfileDto>.Failure("User not found.");

            var transactions = await donationRepository.GetByDonorIdAsync(user.Id, ct);
            var donationsCount = transactions.Count();

            var badges = new List<string>();
            var roles = await userRepository.GetRolesAsync(user.Id, ct);
            if (roles.Contains(nameof(UserRole.Researcher)) && user.VerifiedDeliveriesCount > 10)
            {
                badges.Add("حارس القرية");
            }

            var profile = new UserProfileDto(
                user.Id,
                user.FullName,
                user.PhoneNumber ?? string.Empty,
                user.CreatedAt,
                user.Points,
                user.GetTitle(),
                roles.FirstOrDefault() ?? nameof(UserRole.GeneralUser),
                user.IdentityStatus.ToString(),
                user.IdentityRejectedReason,
                donationsCount,
                badges,
                user.IdentityReviewedAt,
                ErrorLogsAccessPolicy.IsAllowed(user.PhoneNumber, roles.Contains("Hakim"), configuration),
                user.Governorate,
                user.Village,
                user.RegistrationStatus.ToString(),
                user.RegistrationRejectedReason);

            return Result<UserProfileDto>.Success(profile);
        }
    }
}
