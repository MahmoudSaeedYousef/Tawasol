using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Auth;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Application.Features.Admin.RegistrationRequests;

// طلبات التسجيل واسترداد كلمة السر عند الحكيم (قرارا محمود 2 و12).
public record GetRegistrationRequestsQuery(string? Status)
    : IRequest<Result<List<RegistrationRequestDto>>>;

public record ReviewRegistrationCommand(
    Guid UserId, bool Approve, string? Reason, Guid ReviewerId)
    : IRequest<Result<RegistrationRequestDto>>;

public record GetPasswordResetRequestsQuery()
    : IRequest<Result<List<PasswordResetRequestDto>>>;

public record ReviewPasswordResetCommand(
    Guid RequestId, bool Approve, string? Reason, Guid ReviewerId)
    : IRequest<Result<PasswordResetApprovalDto>>;

public class RegistrationRequestCommandHandler(IRegistrationApprovalService service)
    : IRequestHandler<GetRegistrationRequestsQuery, Result<List<RegistrationRequestDto>>>,
      IRequestHandler<ReviewRegistrationCommand, Result<RegistrationRequestDto>>,
      IRequestHandler<GetPasswordResetRequestsQuery, Result<List<PasswordResetRequestDto>>>,
      IRequestHandler<ReviewPasswordResetCommand, Result<PasswordResetApprovalDto>>
{
    public Task<Result<List<RegistrationRequestDto>>> Handle(
        GetRegistrationRequestsQuery request, CancellationToken ct)
        => service.ListRegistrationRequestsAsync(request.Status, ct);

    public Task<Result<RegistrationRequestDto>> Handle(
        ReviewRegistrationCommand request, CancellationToken ct)
        => service.ReviewRegistrationAsync(
            request.UserId, request.Approve, request.Reason, request.ReviewerId, ct);

    public Task<Result<List<PasswordResetRequestDto>>> Handle(
        GetPasswordResetRequestsQuery request, CancellationToken ct)
        => service.ListPasswordResetRequestsAsync(ct);

    public Task<Result<PasswordResetApprovalDto>> Handle(
        ReviewPasswordResetCommand request, CancellationToken ct)
        => service.ReviewPasswordResetAsync(
            request.RequestId, request.Approve, request.Reason, request.ReviewerId, ct);
}
