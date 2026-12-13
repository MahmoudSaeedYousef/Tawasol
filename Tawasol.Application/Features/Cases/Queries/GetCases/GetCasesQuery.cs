using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Cases;
using Tawasol.Domain.Enums;

namespace Tawasol.Application.Features.Cases.Queries.GetCases;

public record GetCasesQuery(
    List<CaseStatus> Statuses,
    string SearchTerm,
    string CategoryFilter,
    bool? isUrgent,
    PaginationParams Pagination,
    Guid? ViewerId = null,
    string? ViewerRole = null,
    Guid? OwnerId = null,
    string? SortBy = null,
    // فلتر المكان (اختياري): محافظة و/أو قرية. null أو فاضي = مفيش فلترة
    string? Governorate = null,
    string? Village = null) : IRequest<PagedResult<CaseResponseDto>>;
