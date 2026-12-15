using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Settings;

namespace Tawasol.Application.Features.Settings.Queries.GetTransferMethods;

// طرق التحويل المفعّلة بس، للصفحة العامة «كيف يعمل واصل».
public record GetTransferMethodsQuery : IRequest<Result<List<TransferMethodDto>>>;
