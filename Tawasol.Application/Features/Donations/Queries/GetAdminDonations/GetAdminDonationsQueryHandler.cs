using MediatR;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Donations.Queries.GetAdminDonations;

// صفحة تبرعات الحكيم: قائمة شاملة للتبرعات المالية (على حالة أو عامة)
// ببحث وفلترة وترقيم، وملخص على الكل. الحكيم بس — الباحث مالوش وصول.
public class GetAdminDonationsQueryHandler(
    IDonationRepository donationRepository,
    ICaseRepository caseRepository,
    IUserRepository userRepository)
    : IRequestHandler<GetAdminDonationsQuery, Result<AdminDonationsDto>>
{
    // الحالات اللي الفلتر بيقبلها بالاسم. أي قيمة تانية (حتى Delivered
    // وCancelled) بتترفض، عشان العقد مع الموبايل يفضل ثابت.
    private static readonly DonationStatus[] FilterableStatuses =
    [
        DonationStatus.Pending,
        DonationStatus.Verified,
        DonationStatus.Rejected
    ];

    // الأغراض الستة بنفس ترتيب تقرير الخزاين وملخص المستخدم
    private static readonly DonationPurpose[] Purposes =
    [
        DonationPurpose.ZakatMal,
        DonationPurpose.ZakatFitr,
        DonationPurpose.Sadaqa,
        DonationPurpose.PlatformOperations,
        DonationPurpose.Feeding,
        DonationPurpose.KaffaratYameen
    ];

    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public async Task<Result<AdminDonationsDto>> Handle(GetAdminDonationsQuery request, CancellationToken ct)
    {
        // الصلاحية بتتأكد هنا كمان، مش في الـ endpoint بس، عشان أي مسار
        // تاني يوصل للاستعلام ده مايعديش من غير حكيم.
        var roles = await userRepository.GetRolesAsync(request.RequesterId, ct);
        if (!roles.Any(CaseAccess.IsHakim))
            return Result<AdminDonationsDto>.Failure(
                CaseAccess.ForbiddenError, "صفحة التبرعات للحكيم بس.");

        if (!TryParseFilter(request.Status, FilterableStatuses, out var status))
            return Result<AdminDonationsDto>.Failure(
                "الحالة لازم تكون Pending أو Verified أو Rejected.");

        if (!TryParseFilter(request.Purpose, Purposes, out var purpose))
            return Result<AdminDonationsDto>.Failure(
                "الغرض لازم يكون اسم غرض معروف: ZakatMal أو ZakatFitr أو Sadaqa أو PlatformOperations أو Feeding أو KaffaratYameen.");

        // الترقيم بيتصلّح بدل ما يترفض: صفحة من ١، وحجم من ١ لـ ١٠٠
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(
            request.PageSize <= 0 ? DefaultPageSize : request.PageSize, 1, MaxPageSize);

        var all = await donationRepository.GetAllFinancialAsync(ct);

        // أسماء المتبرعين مرة واحدة، عشان البحث بالاسم والعرض في الصفحة
        var donorIds = all
            .Where(d => d.DonorId.HasValue)
            .Select(d => d.DonorId!.Value)
            .Distinct()
            .ToList();
        var donorNames = donorIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await userRepository.GetByIdsAsync(donorIds, ct))
                .ToDictionary(u => u.Id, u => u.FullName);

        string DonorNameOf(Donation donation) =>
            donation.IsGuestDonation
                ? "تبرع ضيف"
                : donation.DonorId.HasValue
                    && donorNames.TryGetValue(donation.DonorId.Value, out var name)
                    && !string.IsNullOrWhiteSpace(name)
                    ? name
                    : "متبرع";

        var search = request.Search?.Trim();

        var filtered = all
            .Where(d => status is null || d.Status == status.Value)
            .Where(d => purpose is null || d.DonationPurpose == purpose.Value)
            .Where(d => !request.GeneralOnly || d.CaseId is null)
            .Where(d => string.IsNullOrEmpty(search)
                        || (d.ReferenceCode?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false)
                        || DonorNameOf(d).Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(d => d.CreatedAt)
            .ToList();

        var skip = (long)(page - 1) * pageSize;
        var pageItems = skip >= filtered.Count
            ? new List<Donation>()
            : filtered.Skip((int)skip).Take(pageSize).ToList();

        var items = new List<AdminDonationItemDto>();
        foreach (var donation in pageItems)
        {
            // عنوان الحالة لعناصر الصفحة بس، مش لكل القائمة
            string? caseTitle = null;
            if (donation.CaseId.HasValue)
            {
                var @case = await caseRepository.GetByIdAsync(donation.CaseId.Value, ct);
                caseTitle = @case?.Title;
            }

            string? surplusCaseTitle = null;
            if (donation.SurplusIntendedCaseId.HasValue)
            {
                var intended = await caseRepository.GetByIdAsync(
                    donation.SurplusIntendedCaseId.Value, ct);
                surplusCaseTitle = intended?.Title;
            }

            items.Add(new AdminDonationItemDto
            {
                Id = donation.Id,
                Amount = donation.Amount ?? 0,
                Purpose = donation.DonationPurpose.ToString(),
                Status = donation.Status.ToString(),
                CaseId = donation.CaseId,
                CaseTitle = caseTitle,
                DonorName = DonorNameOf(donation),
                IsAnonymous = donation.IsAnonymous,
                IsGuest = donation.IsGuestDonation,
                ReferenceCode = donation.ReferenceCode,
                ReceiptUrl = donation.ReceiptUrl,
                ReceiptContentType = donation.ReceiptContentType,
                CreatedAt = donation.CreatedAt,
                ExpiresAt = donation.ConfirmDeadline,
                RejectReason = donation.RejectionReason,
                TransferMethodId = donation.TransferMethodId,
                TransferMethodKind = donation.TransferMethodKind,
                IsSurplus = donation.IsSurplusAwaitingDecision,
                SurplusIntendedCaseId = donation.SurplusIntendedCaseId,
                SurplusIntendedCaseTitle = surplusCaseTitle,
                SurplusReason = donation.SurplusReason,
                PaymentCode = donation.ReferenceCode,
                SurplusResolution = donation.IsSurplus
                    ? donation.SurplusResolution.ToString() : null,
                SurplusRedirectedToCaseId = donation.SurplusRedirectedToCaseId,
                SurplusRefundRequestedAtUtc = donation.SurplusRefundRequestedAtUtc,
                SurplusResolvedAtUtc = donation.SurplusResolvedAtUtc,
                NeedsDonorChoice = donation.IsSurplusAwaitingDecision,
                ReasonCode = donation.IsSurplusAwaitingDecision
                    ? donation.SurplusReason : null,
                Outcome = DonationQueueConversion.OutcomeFor(donation),
                TransferMethodNumber = donation.TransferMethodNumber,
                TransferMethodRecipientName = donation.TransferMethodRecipientName,
                TransferMethodNoteInstruction = donation.TransferMethodNoteInstruction,
                TransferMethodPaymentLink = donation.TransferMethodPaymentLink,
                    IsSuspended = donation.IsSuspended,
                    SuspensionReason = donation.SuspensionReason,
                    CompletionDeadlineUtc = donation.CompletionDeadlineUtc,
                    IsSuspensionOverdue = donation.IsSuspensionOverdue(DateTime.UtcNow),
                    NeedsHakimSettlement = donation.NeedsHakimSettlement,
                    DonorDeletedAtUtc = donation.DonorDeletedAtUtc
            });
        }

        return Result<AdminDonationsDto>.Success(new AdminDonationsDto
        {
            Items = items,
            Page = page,
            PageSize = pageSize,
            TotalCount = filtered.Count,
            Summary = BuildSummary(all)
        });
    }

    // الملخص على كل التبرعات المالية، مهما كان الفلتر أو البحث أو الصفحة
    private static AdminDonationsSummaryDto BuildSummary(List<Donation> all)
    {
        var pending = all.Where(d => d.Status == DonationStatus.Pending).ToList();
        var verified = all.Where(d => d.Status == DonationStatus.Verified).ToList();

        return new AdminDonationsSummaryDto
        {
            PendingCount = pending.Count,
            PendingTotal = pending.Sum(d => d.Amount ?? 0),
            VerifiedTotal = verified.Sum(d => d.Amount ?? 0),
            ByPurpose = Purposes.Select(purpose => new AdminDonationPurposeSummaryDto
            {
                Purpose = purpose.ToString(),
                PendingCount = pending.Count(d => d.DonationPurpose == purpose),
                PendingTotal = pending
                    .Where(d => d.DonationPurpose == purpose)
                    .Sum(d => d.Amount ?? 0),
                VerifiedCount = verified.Count(d => d.DonationPurpose == purpose),
                VerifiedTotal = verified
                    .Where(d => d.DonationPurpose == purpose)
                    .Sum(d => d.Amount ?? 0)
            }).ToList()
        };
    }

    // الفاضي = من غير فلتر. الاسم بس هو المقبول (من غير حساسية لحالة
    // الحروف)، والأرقام أو أي اسم بره القائمة بتترفض.
    private static bool TryParseFilter<TEnum>(
        string? raw, TEnum[] allowed, out TEnum? value)
        where TEnum : struct, Enum
    {
        value = null;

        if (string.IsNullOrWhiteSpace(raw))
            return true;

        var name = raw.Trim();
        foreach (var candidate in allowed)
        {
            if (string.Equals(candidate.ToString(), name, StringComparison.OrdinalIgnoreCase))
            {
                value = candidate;
                return true;
            }
        }

        return false;
    }
}
