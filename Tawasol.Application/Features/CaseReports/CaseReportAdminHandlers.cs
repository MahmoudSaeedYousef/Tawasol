using MediatR;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.DTOs.CaseReports;
using Tawasol.Application.Features.Admin.Commands.AddTestExemption;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.CaseReports;

// إدارة بلاغات «بلّغ عن حالة» للحكيم بس (قرار محمود 2026-12-28):
// قايمة الأحدث أولاً مع تنبيه تكرار الرقم، تغيير حالة يدوي،
// عدّاد الجديد جوه التطبيق (مفيش إشعار فوري)، ومفتاح قفل
// الاستقبال مؤقتاً. الباحث والمستخدم العادي والزائر ممنوعين:
// الـendpoint بيفرض دور Hakim وIsHakim هنا فحص تاني.
public record GetCaseReportsQuery(string? Status, bool IsHakim)
    : IRequest<Result<List<CaseReportDto>>>;

public record UpdateCaseReportStatusCommand(Guid Id, string? Status, bool IsHakim)
    : IRequest<Result<CaseReportDto>>;

public record GetCaseReportNewCountQuery(bool IsHakim)
    : IRequest<Result<CaseReportNewCountDto>>;

public record GetCaseReportsSettingsQuery(bool IsHakim)
    : IRequest<Result<CaseReportsSettingsDto>>;

public record SetCaseReportsEnabledCommand(bool Enabled, Guid ActorId, bool IsHakim)
    : IRequest<Result<CaseReportsSettingsDto>>;

public class CaseReportAdminHandlers(
    ICaseReportRepository reports,
    ISettingsService settingsService,
    IUnitOfWork unitOfWork,
    ILogger<CaseReportAdminHandlers> logger,
    TimeProvider? timeProvider = null,
    ICaseUpdateService? caseUpdateService = null)
    : IRequestHandler<GetCaseReportsQuery, Result<List<CaseReportDto>>>,
      IRequestHandler<UpdateCaseReportStatusCommand, Result<CaseReportDto>>,
      IRequestHandler<GetCaseReportNewCountQuery, Result<CaseReportNewCountDto>>,
      IRequestHandler<GetCaseReportsSettingsQuery, Result<CaseReportsSettingsDto>>,
      IRequestHandler<SetCaseReportsEnabledCommand, Result<CaseReportsSettingsDto>>
{
    public const string InvalidStatus = "CASE_REPORT_STATUS_INVALID";
    public const string NotFound = "CASE_REPORT_NOT_FOUND";

    private const string ForbiddenMessage = "بلاغات «بلّغ عن حالة» للحكيم بس.";

    public async Task<Result<List<CaseReportDto>>> Handle(
        GetCaseReportsQuery request, CancellationToken ct)
    {
        if (!request.IsHakim)
            return Forbidden<List<CaseReportDto>>();

        CaseReportStatus? status = null;
        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            if (!TryParseStatus(request.Status, out var parsed))
                return Result<List<CaseReportDto>>.Failure(
                    InvalidStatus,
                    "حالة البلاغ لازم تكون New أو Contacted أو Done.",
                    code: InvalidStatus);
            status = parsed;
        }

        var rows = await reports.ListForHakimAsync(status, ct);
        return Result<List<CaseReportDto>>.Success(
            rows.Select(r => ToDto(r.Report, r.IsPossibleDuplicate)).ToList(),
            "تم جلب البلاغات.");
    }

    public async Task<Result<CaseReportDto>> Handle(
        UpdateCaseReportStatusCommand request, CancellationToken ct)
    {
        if (!request.IsHakim)
            return Forbidden<CaseReportDto>();

        if (!TryParseStatus(request.Status, out var status))
            return Result<CaseReportDto>.Failure(
                InvalidStatus,
                "حالة البلاغ لازم تكون New أو Contacted أو Done.",
                code: InvalidStatus);

        var report = await reports.GetByIdAsync(request.Id, ct);
        if (report is null)
            return Result<CaseReportDto>.Failure(
                NotFound, "البلاغ مش موجود.", code: NotFound);

        report.ChangeStatus(status, NowUtc());
        await unitOfWork.SaveChangesAsync(ct);

        // شاشة حكيم تاني وعدّاده يتحدثوا صامت
        if (caseUpdateService is not null)
            await caseUpdateService.NotifyCaseIntakeReportStatusChangedAsync(
                report.Id, report.Status.ToString());

        // تنبيه التكرار في الرد زي القايمة بالظبط: الرقم ظهر في
        // بلاغ أقدم ولا لأ
        var isDuplicate = await reports.HasOlderReportWithPhoneAsync(
            report.ContactPhone, report.CreatedAt, ct);

        return Result<CaseReportDto>.Success(
            ToDto(report, isDuplicate), "اتحدّثت حالة البلاغ.");
    }

    public async Task<Result<CaseReportNewCountDto>> Handle(
        GetCaseReportNewCountQuery request, CancellationToken ct)
    {
        if (!request.IsHakim)
            return Forbidden<CaseReportNewCountDto>();

        var count = await reports.CountNewAsync(ct);
        return Result<CaseReportNewCountDto>.Success(
            new CaseReportNewCountDto(count), "تم جلب عدّاد البلاغات الجديدة.");
    }

    public async Task<Result<CaseReportsSettingsDto>> Handle(
        GetCaseReportsSettingsQuery request, CancellationToken ct)
    {
        if (!request.IsHakim)
            return Forbidden<CaseReportsSettingsDto>();

        var enabled = await settingsService.GetBoolAsync(
            AppSettingKeys.CaseReportsEnabled, fallback: true, ct);
        return Result<CaseReportsSettingsDto>.Success(
            new CaseReportsSettingsDto(enabled), "تم جلب إعداد استقبال البلاغات.");
    }

    public async Task<Result<CaseReportsSettingsDto>> Handle(
        SetCaseReportsEnabledCommand request, CancellationToken ct)
    {
        if (!request.IsHakim)
            return Forbidden<CaseReportsSettingsDto>();

        // الحفظ بنمط إعدادات المنصة: الصف فيه مين عدّل وامتى
        await settingsService.SetAsync(
            AppSettingKeys.CaseReportsEnabled,
            request.Enabled,
            request.ActorId,
            ct,
            AppSettingKeys.CaseReportsEnabledDescription);

        logger.LogWarning(
            "Case reports intake switch changed. Enabled: {Enabled}, ChangedByUserId: {UserId}, ChangedAtUtc: {ChangedAtUtc}",
            request.Enabled, request.ActorId, DateTimeOffset.UtcNow);

        // مفتاح عام: مدخل البلاغ يظهر/يختفي عند الكل من غير إعادة فتح
        if (caseUpdateService is not null)
            await caseUpdateService.NotifyAppSettingChangedAsync(
                AppSettingKeys.CaseReportsEnabled);

        return Result<CaseReportsSettingsDto>.Success(
            new CaseReportsSettingsDto(request.Enabled),
            request.Enabled
                ? "استقبال البلاغات شغال."
                : "استقبال البلاغات متوقف مؤقتاً.");
    }

    // New / Contacted / Done بس، من غير حساسية لحالة الأحرف.
    // أرقام (0/1/2) وأسماء تانية مرفوضة عشان العقد يفضل واضح
    private static bool TryParseStatus(string? value, out CaseReportStatus status)
    {
        status = default;
        return value?.Trim().ToLowerInvariant() switch
        {
            "new" => Assign(CaseReportStatus.New, out status),
            "contacted" => Assign(CaseReportStatus.Contacted, out status),
            "done" => Assign(CaseReportStatus.Done, out status),
            _ => false
        };

        static bool Assign(CaseReportStatus parsed, out CaseReportStatus target)
        {
            target = parsed;
            return true;
        }
    }

    private static Result<T> Forbidden<T>() =>
        Result<T>.Failure(
            AddTestExemptionCommandHandler.Forbidden, ForbiddenMessage,
            code: AddTestExemptionCommandHandler.Forbidden);

    private static CaseReportDto ToDto(CaseReport report, bool isPossibleDuplicate) => new(
        report.Id,
        report.FamilyName,
        report.ContactPhone,
        report.Area,
        report.NeedSummary,
        report.FamilyConsent,
        report.Status.ToString(),
        report.CreatedAt,
        isPossibleDuplicate);

    private DateTime NowUtc() =>
        (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime;
}
