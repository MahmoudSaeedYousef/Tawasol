using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Users;

namespace Tawasol.Application.Features.Users.Queries.GetPendingIdentities;

// طابور مراجعة الهوية عند الحكيم: كل اللي رفعوا صورة بطاقة ومستنيين قرار
public record GetPendingIdentitiesQuery : IRequest<Result<List<PendingIdentityDto>>>;
