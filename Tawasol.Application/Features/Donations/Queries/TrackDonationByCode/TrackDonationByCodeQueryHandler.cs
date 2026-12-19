using MediatR;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Application.Features.Donations.Queries.TrackDonationByCode;

public class TrackDonationByCodeQueryHandler(
    IDonationRepository donationRepository,
    IInKindDonationRepository inKindDonationRepository)
    : IRequestHandler<TrackDonationByCodeQuery, Result<DonationTrackingDto>>
{
    // أكواد ثابتة، عشان الـendpoint يرد 400 و404 برسايل واضحة
    public const string CodeInvalid = "REFERENCE_CODE_INVALID";
    public const string CodeNotFound = "REFERENCE_CODE_NOT_FOUND";

    public async Task<Result<DonationTrackingDto>> Handle(
        TrackDonationByCodeQuery request, CancellationToken ct)
    {
        // نفس تحقق الأبجدية اللي التوليد بيستخدمه: ٦ لـ ٨ من غير 0 و1 وO وI.
        // الكود الغلط في الشكل بيرجع 400، والكود الصحيح اللي مش موجود 404 —
        // الاتنين من غير أي تفصيل عن الأبجدية نفسها.
        if (!GuestReferenceCode.IsValid(request.Code))
            return Result<DonationTrackingDto>.Failure(
                CodeInvalid, "الكود لازم يكون من ٦ لـ ٨ حروف أو أرقام، من غير 0 و1 وO وI.");

        var code = GuestReferenceCode.Normalize(request.Code!);

        // التبرعات المالية (وكمان تبرعات الضيف) في جدول Donations
        var row = await donationRepository.GetByReferenceCodeAsync(code, ct);

        if (row is not null)
            return Result<DonationTrackingDto>.Success(BuildFinancial(row, code));

        // التعهدات العينية في جدول تاني، فبندور فيها بعد ما المالي يخيب.
        // نفس الكود مش بيتكرر بين الجدولين (التوليد بيفحص الاتنين، والـbackfill
        // كمان)، فالترتيب هنا مش بيخفي حاجة.
        var inKindRow = await inKindDonationRepository.GetByReferenceCodeAsync(code, ct);

        if (inKindRow is null)
            return Result<DonationTrackingDto>.Failure(
                CodeNotFound, "مفيش تبرع بالكود ده. راجع الكود وجرب تاني.");

        return Result<DonationTrackingDto>.Success(BuildInKind(inKindRow, code));
    }

    // التبرع المالي: مبلغ وغرض وإيصال ومهلة تأكيد تحويل.
    private static DonationTrackingDto BuildFinancial(GuestDonationRow row, string code)
    {
        var donation = row.Donation;
        var nowUtc = DateTime.UtcNow;

        // مهلة التأكيد موجودة في التحويلات اللي بتحتاج مراجعة بس
        var hoursLeft = donation.ConfirmDeadline.HasValue
            ? donation.HoursLeftToConfirm(nowUtc)
            : (int?)null;

        return new DonationTrackingDto(
            donation.ReferenceCode ?? code,
            donation.Id,
            donation.Status.ToString(),
            donation.Type.ToString(),
            donation.Amount ?? 0,
            // التبرع المالي مالوش كمية ولا بند
            null,
            null,
            donation.DonationPurpose.ToString(),
            donation.CaseId,
            row.CaseTitle,
            donation.CaseItemId,
            donation.CreatedAt,
            !string.IsNullOrWhiteSpace(donation.ReceiptUrl),
            donation.RejectionReason,
            donation.ConfirmDeadline,
            hoursLeft,
            // زر «ارفع الإيصال» بيظهر بنفس شرط السيرفر بالظبط: مالي، لسه
            // مستني المراجعة، ومفيش إيصال مرفوع
            donation.CanAttachReceiptByCode,
            donation.IsSurplusAwaitingDecision,
            donation.IsSurplusAwaitingDecision ? donation.SurplusReason : null,
            donation.IsSurplus ? donation.SurplusResolution.ToString() : null,
            donation.IsSurplusAwaitingDecision
                ? DonationQueueConversion.SurplusOptions : null,
            donation.SurplusIntendedCaseId,
            NeedsDonorChoice: donation.IsSurplusAwaitingDecision,
            ReasonCode: donation.IsSurplusAwaitingDecision
                ? donation.SurplusReason : null,
            SurplusIntendedCaseTitle: row.SurplusIntendedCaseTitle,
            TransferMethodKind: donation.TransferMethodKind,
            Outcome: DonationQueueConversion.OutcomeFor(donation),
            IsSuspended: donation.IsSuspended,
            SuspensionReason: donation.IsSuspended ? donation.SuspensionReason : null,
            CompletionDeadlineUtc: donation.IsSuspended
                ? donation.CompletionDeadlineUtc : null,
            IsSuspensionOverdue: donation.IsSuspensionOverdue(nowUtc));
    }

    // التعهد العيني: كمية واسم بند، ومفيش مبلغ ولا غرض ولا إيصال تحويل.
    // المعلّق مستني قرار الحكيم من غير مهلة انتهاء (قرار 9).
    private static DonationTrackingDto BuildInKind(InKindDonationRow row, string code)
    {
        var pledge = row.Donation;
        var nowUtc = DateTime.UtcNow;

        return new DonationTrackingDto(
            pledge.ReferenceCode ?? code,
            pledge.Id,
            pledge.Status.ToString(),
            nameof(DonationType.InKind),
            0,
            pledge.Quantity,
            row.ItemName,
            // الغرض للتبرع المالي بس، والكمية واسم البند هما اللي بيتعرضوا هنا
            string.Empty,
            row.CaseId,
            row.CaseTitle,
            pledge.CaseItemId,
            pledge.CreatedAt,
            // التعهد العيني مالوش إيصال تحويل، إثباته صورة بترفع بعد القبول
            false,
            pledge.RejectionReasonForDonor,
            pledge.PendingConfirmationDeadline,
            pledge.PendingHoursLeftToConfirm(nowUtc),
            false);
    }
}
