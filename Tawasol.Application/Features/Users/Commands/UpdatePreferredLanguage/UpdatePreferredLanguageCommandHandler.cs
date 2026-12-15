using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Users.Commands.UpdatePreferredLanguage;

public class UpdatePreferredLanguageCommandHandler(
    IUserRepository userRepository,
    IUnitOfWork unitOfWork)
    : IRequestHandler<UpdatePreferredLanguageCommand, Result<string>>
{
    public async Task<Result<string>> Handle(
        UpdatePreferredLanguageCommand request, CancellationToken ct)
    {
        var user = await userRepository.GetByIdAsync(request.UserId, ct);
        if (user == null) return Result<string>.Failure("User not found.");

        user.SetPreferredLanguage(request.Language);
        await unitOfWork.SaveChangesAsync(ct);

        return Result<string>.Success(
            user.PreferredLanguage, "Preferred language updated.");
    }
}
