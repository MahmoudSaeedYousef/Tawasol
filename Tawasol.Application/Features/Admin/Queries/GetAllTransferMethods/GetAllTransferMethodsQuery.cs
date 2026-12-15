using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Settings;

namespace Tawasol.Application.Features.Admin.Queries.GetAllTransferMethods;

// كل طرق التحويل للمراجعة من لوحة الحكيم: المقفول والمفتوح.
public record GetAllTransferMethodsQuery : IRequest<Result<List<TransferMethodDto>>>;
