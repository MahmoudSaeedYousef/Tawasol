using MediatR;
using Tawasol.Application.Common.CaseReports;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.DTOs.CaseReports;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Application.Features.CaseReports;

public class SubmitCaseReportCommandHandler(
    ICaseReportRepository reports,
    ISettingsService settingsService,
    IUnitOfWork unitOfWork,
    TimeProvider? timeProvider = null,
    ICaseUpdateService? caseUpdateService = null)
    : IRequestHandler<SubmitCaseReportCommand, Result<SubmitCaseReportResponseDto>>
{
    // أكواد ثابتة للعميل يفرّق بيها سبب الرفض من غير تخمين من
    // نص الرسالة، والـendpoint بيحوّلها لحالة HTTP: القفل 403
    // والحد 429 والباقي 400
    public const string Disabled = "CASE_REPORTS_DISABLED";
    public const string LimitReached = "CASE_REPORT_LIMIT_REACHED";
    public const string ConsentRequired = "CASE_REPORT_CONSENT_REQUIRED";
    public const string InvalidPhone = "CASE_REPORT_INVALID_PHONE";

    public async Task<Result<SubmitCaseReportResponseDto>> Handle(
        SubmitCaseReportCommand request, CancellationToken ct)
    {
        // الموافقة والرقم بيتحققوا في الـvalidator كمان، وبيتعاد
        // فحصهم هنا عشان أي مسار يوصل للـhandler مباشرة ما يعدّيش
        // بلاغ من غير موافقة أو برقم غلط
        if (!request.FamilyConsent)
            return Result<SubmitCaseReportResponseDto>.Failure(
                ConsentRequired,
                "لازم تأكد إن الأسرة موافقة إننا نتواصل معاها.",
                code: ConsentRequired);

        var contactPhone = PhoneNumber.Normalize(request.ContactPhone);
        if (!PhoneNumber.IsEgyptianMobile(contactPhone))
            return Result<SubmitCaseReportResponseDto>.Failure(
                InvalidPhone,
                "اكتب رقم موبايل مصري صحيح للتواصل.",
                code: InvalidPhone);

        // مفتاح الحكيم: مقفول = رفض هادي، والبلاغات اللي وصلت
        // قبل القفل بتفضل عنده زي ما هي
        var enabled = await settingsService.GetBoolAsync(
            AppSettingKeys.CaseReportsEnabled, fallback: true, ct);
        if (!enabled)
            return Result<SubmitCaseReportResponseDto>.Failure(
                Disabled,
                "استقبال البلاغات متوقف مؤقتاً. شكراً لاهتمامك، جرّب تاني بعد فترة.",
                code: Disabled);

        var nowUtc = (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime;

        // حد نفس رقم التواصل: 3 بلاغات في 30 يوم
        var byPhone = await reports.CountByContactPhoneSinceAsync(
            contactPhone,
            nowUtc.AddDays(-CaseReportLimits.ContactPhoneWindowDays), ct);
        if (byPhone >= CaseReportLimits.MaxPerContactPhone)
            return LimitFailure();

        // حد نفس عنوان الشبكة (بهاشه بس): 5 بلاغات في اليوم.
        // لو الهاش مش متاح لأي سبب بنعدّي الحد ده وحد الرقم
        // لسه شغال، بدل ما نرفض بلاغ حقيقي
        var ipHash = string.IsNullOrWhiteSpace(request.IpHash)
            ? null
            : request.IpHash.Trim();
        if (ipHash is not null)
        {
            var byIp = await reports.CountByIpHashSinceAsync(
                ipHash,
                nowUtc.AddHours(-CaseReportLimits.IpHashWindowHours), ct);
            if (byIp >= CaseReportLimits.MaxPerIpHash)
                return LimitFailure();
        }

        var report = new CaseReport(
            request.FamilyName ?? string.Empty,
            contactPhone,
            request.Area ?? string.Empty,
            request.NeedSummary ?? string.Empty,
            familyConsent: true,
            ipHash,
            nowUtc);

        await reports.AddAsync(report, ct);
        await unitOfWork.SaveChangesAsync(ct);

        // إشارة صامتة للحكيم بس (معرّف وحالة): قائمته وعدّاده
        // المفتوحين يتحدثوا، من غير إشعار فوري ولا بيانات أسرة
        if (caseUpdateService is not null)
            await caseUpdateService.NotifyCaseIntakeReportSubmittedAsync(
                report.Id, report.Status.ToString());

        // تأكيد استلام بس: من غير id ولا كود متابعة، ومفيش إشعار
        // فوري — الحكيم بيشوف العدّاد جوه التطبيق ويراجع دفعة واحدة
        return Result<SubmitCaseReportResponseDto>.Success(
            new SubmitCaseReportResponseDto(Received: true),
            "وصلنا بلاغك، شكراً لاهتمامك. اللجنة هتراجعه وتتواصل مع الأسرة لو محتاجة.");
    }

    // رسالة هادية واحدة للحدين، من غير ما تقول أنهي حد اتضرب
    // ولا تكشف إن الرقم اتبلغ عنه قبل كده
    private static Result<SubmitCaseReportResponseDto> LimitFailure() =>
        Result<SubmitCaseReportResponseDto>.Failure(
            LimitReached,
            "وصلنا الحد الأقصى من البلاغات الفترة دي. شكراً لاهتمامك، جرّب تاني بعد فترة.",
            code: LimitReached);
}
