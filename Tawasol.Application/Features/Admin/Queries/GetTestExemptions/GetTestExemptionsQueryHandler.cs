using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Admin;
using Tawasol.Application.Features.Admin.Commands.AddTestExemption;
using Tawasol.Application.Features.Admin.TestExemptions;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Admin.Queries.GetTestExemptions;

public class GetTestExemptionsQueryHandler(
    ITestExemptionRepository exemptions,
    IUserRepository users)
    : IRequestHandler<GetTestExemptionsQuery, Result<List<TestExemptionDto>>>
{
    public async Task<Result<List<TestExemptionDto>>> Handle(
        GetTestExemptionsQuery request, CancellationToken ct)
    {
        if (!request.IsHakim)
            return Result<List<TestExemptionDto>>.Failure(
                AddTestExemptionCommandHandler.Forbidden, "إدارة استثناءات التجربة للحكيم بس.");

        var all = await exemptions.GetAllAsync(ct);

        // معاينة الحساب رقم مقنّع: بنجيب الحسابات مرة واحدة
        var accountIds = all
            .Where(e => e.Type == TestExemptionType.Account && e.UserId.HasValue)
            .Select(e => e.UserId!.Value)
            .Distinct()
            .ToList();
        var accountUsers = accountIds.Count == 0
            ? new Dictionary<Guid, Domain.Entities.User>()
            : (await users.GetByIdsAsync(accountIds, ct)).ToDictionary(u => u.Id);

        var result = all
            .Select(e => TestExemptionMapping.ToDto(
                e,
                e.UserId.HasValue && accountUsers.TryGetValue(e.UserId.Value, out var user)
                    ? user
                    : null))
            .ToList();

        return Result<List<TestExemptionDto>>.Success(result, "تم جلب استثناءات التجربة.");
    }
}
