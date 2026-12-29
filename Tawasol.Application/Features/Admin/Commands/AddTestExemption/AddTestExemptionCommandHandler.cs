using MediatR;
using Microsoft.Extensions.Logging;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.DTOs.Admin;
using Tawasol.Application.Features.Admin.TestExemptions;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Admin.Commands.AddTestExemption;

public class AddTestExemptionCommandHandler(
    ITestExemptionRepository exemptions,
    IUserRepository users,
    IUnitOfWork unitOfWork,
    IRateLimitGate gate,
    ILogger<AddTestExemptionCommandHandler> logger,
    ICaseUpdateService? caseUpdateService = null)
    : IRequestHandler<AddTestExemptionCommand, Result<TestExemptionDto>>
{
    public const string Forbidden = "FORBIDDEN";
    public const string InvalidType = "TEST_EXEMPTION_INVALID_TYPE";
    public const string FingerprintRequired = "TEST_EXEMPTION_FINGERPRINT_REQUIRED";
    public const string AccountIdentifierRequired = "TEST_EXEMPTION_ACCOUNT_REQUIRED";
    public const string AccountNotFound = "TEST_EXEMPTION_ACCOUNT_NOT_FOUND";

    // نفس سقف هيدر الجهاز في مفتاح حد الساعة: أطول من كده الهاش
    // مش هيطابق اللي الحد بيحسبه، فبنرفض بدل ما نخزن استثناء ميت.
    private const int MaxFingerprintLength = 256;

    public async Task<Result<TestExemptionDto>> Handle(
        AddTestExemptionCommand request, CancellationToken ct)
    {
        // الصلاحية على الـendpoint (Hakim بس) ودي طبقة تانية مقصودة:
        // القائمة دي بتفتح حدود، فمفيش طريق ليها من غير حكيم.
        if (!request.IsHakim)
            return Result<TestExemptionDto>.Failure(Forbidden, "إدارة استثناءات التجربة للحكيم بس.");

        var type = request.Type?.Trim().ToLowerInvariant();
        return type switch
        {
            TestExemptionMapping.DeviceType => await AddDeviceAsync(request, ct),
            TestExemptionMapping.AccountType => await AddAccountAsync(request, ct),
            _ => Result<TestExemptionDto>.Failure(
                InvalidType, "نوع الاستثناء لازم يكون device أو account.")
        };
    }

    private async Task<Result<TestExemptionDto>> AddDeviceAsync(
        AddTestExemptionCommand request, CancellationToken ct)
    {
        var fingerprint = request.Fingerprint?.Trim();
        if (string.IsNullOrEmpty(fingerprint) || fingerprint.Length > MaxFingerprintLength)
            return Result<TestExemptionDto>.Failure(
                FingerprintRequired, "بصمة الجهاز مطلوبة (نفس قيمة X-Device-Id).");

        // البصمة الخام ما بتتخزنش: الهاش بس، وهو نفسه اللي حد
        // الساعة والسقف اليومي بيحسبوه من الهيدر في كل طلب.
        var hash = GuestFingerprint.ComputeDevice(fingerprint)!;

        var existing = await exemptions.GetByDeviceHashAsync(hash, ct);
        if (existing is not null)
            return Result<TestExemptionDto>.Success(
                TestExemptionMapping.ToDto(existing), "الجهاز ده مستثنى أصلاً.");

        var exemption = TestExemption.ForDevice(
            request.Label ?? string.Empty, hash, request.ActorId);
        await exemptions.AddAsync(exemption, ct);
        await unitOfWork.SaveChangesAsync(ct);
        await gate.RefreshAsync(ct);
        await NotifyExemptionsChangedAsync();

        logger.LogWarning(
            "Test exemption added. Type: device, ExemptionId: {ExemptionId}, AddedByUserId: {UserId}",
            exemption.Id, request.ActorId);

        return Result<TestExemptionDto>.Success(
            TestExemptionMapping.ToDto(exemption), "تمت إضافة استثناء الجهاز.");
    }

    private async Task<Result<TestExemptionDto>> AddAccountAsync(
        AddTestExemptionCommand request, CancellationToken ct)
    {
        var identifier = request.AccountIdentifier?.Trim();
        if (string.IsNullOrEmpty(identifier))
            return Result<TestExemptionDto>.Failure(
                AccountIdentifierRequired, "رقم الموبايل أو معرّف الحساب مطلوب.");

        var user = await ResolveUserAsync(identifier, ct);
        if (user is null)
            return Result<TestExemptionDto>.Failure(
                AccountNotFound, "مفيش حساب بالرقم أو المعرّف ده.");

        var existing = await exemptions.GetByUserIdAsync(user.Id, ct);
        if (existing is not null)
            return Result<TestExemptionDto>.Success(
                TestExemptionMapping.ToDto(existing, user), "الحساب ده مستثنى أصلاً.");

        var label = string.IsNullOrWhiteSpace(request.Label) ? user.FullName : request.Label;
        var exemption = TestExemption.ForAccount(label, user.Id, request.ActorId);
        await exemptions.AddAsync(exemption, ct);
        await unitOfWork.SaveChangesAsync(ct);
        await gate.RefreshAsync(ct);
        await NotifyExemptionsChangedAsync();

        logger.LogWarning(
            "Test exemption added. Type: account, ExemptionId: {ExemptionId}, AddedByUserId: {UserId}",
            exemption.Id, request.ActorId);

        return Result<TestExemptionDto>.Success(
            TestExemptionMapping.ToDto(exemption, user), "تمت إضافة استثناء الحساب.");
    }

    // المعرّف يا Guid الحساب، يا رقم موبايل بأي صيغة مصرية
    // (010... أو +2010... أو 002010...) وبيتوحّد قبل البحث،
    // مع تجربة الصيغة زي ما اتبعتت لو الحساب متسجل بيها.
    private async Task<User?> ResolveUserAsync(string identifier, CancellationToken ct)
    {
        if (Guid.TryParse(identifier, out var userId))
            return await users.GetByIdAsync(userId, ct);

        var normalized = AuthRateLimitKey.NormalizePhone(identifier);
        if (normalized is not null)
        {
            var byNormalized = await users.GetByPhoneAsync(normalized, ct);
            if (byNormalized is not null) return byNormalized;
        }

        return await users.GetByPhoneAsync(identifier, ct);
    }

    // شاشة استثناءات حكيم تاني تتحدث صامت (مفتاح إعداد داخلي،
    // الإشارة للحكيم بس ومفيهاش بيانات جهاز أو حساب)
    private async Task NotifyExemptionsChangedAsync()
    {
        if (caseUpdateService is not null)
            await caseUpdateService.NotifyAppSettingChangedAsync("testExemptions");
    }
}
