using System.Globalization;
using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tawasol.Application.Common.Donations;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Security;
using Tawasol.Application.DTOs.Donations;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;
using Tawasol.Application.Features.Donations.Commands.AcceptPledge;
using Tawasol.Application.Features.Donations.Commands.CancelAcceptedPledge;
using Tawasol.Application.Features.Donations.Commands.ConfirmDelivery;
using Tawasol.Application.Features.Donations.Commands.Donate;
using Tawasol.Application.Features.Donations.Commands.DonateToFund;
using Tawasol.Application.Features.Donations.Commands.ExtendDonationDeadline;
using Tawasol.Application.Features.Donations.Commands.GuestDonate;
using Tawasol.Application.Features.Donations.Commands.PledgeInKindDonation;
using Tawasol.Application.Features.Donations.Commands.RejectDonation;
using Tawasol.Application.Features.Donations.Commands.RejectPledge;
using Tawasol.Application.Features.Donations.Commands.SuspendDonation;
using Tawasol.Application.Features.Donations.Commands.SubmitPledgeProof;
using Tawasol.Application.Features.Donations.Commands.UploadDonationReceipt;
using Tawasol.Application.Features.Donations.Commands.UploadDonationReceiptByCode;
using Tawasol.Application.Features.Donations.Commands.VerifyDonation;
using Tawasol.Application.Features.Donations.Surplus;
using Tawasol.Application.Features.Donations.Queries.GetDonorHistory;
using Tawasol.Application.Features.Donations.Queries.GetGuestDonations;
using Tawasol.Application.Features.Donations.Queries.GetAdminDonations;
using Tawasol.Application.Features.Donations.Queries.GetAdminPledges;
using Tawasol.Application.Features.Donations.Queries.GetFundsReport;
using Tawasol.Application.Features.Donations.Queries.GetDonationReferenceCode;
using Tawasol.Application.Features.Donations.Queries.GetMyDonationSummary;
using Tawasol.Application.Features.Donations.Queries.TrackDonationByCode;
using Tawasol.Application.Features.Donations.Queries.GetMyPledges;
using Tawasol.Application.Features.Donations.Queries.GetPendingDonations;
using Tawasol.Application.Features.Donations.Queries.GetPendingPledges;
using Tawasol.Domain.Enums;

namespace Tawasol.API.Endpoints;

// جسم إلغاء التعهد: نفس الحقول اللي التطبيق بيبعتها، وصاحب التعهد بيتحدد من التوكن
public record CancelPledgeRequest(Guid PledgeId, Guid CaseId, Guid CaseItemId, int Quantity);

// حسم الفائض: صاحب الفائض المسجل بالتوكن ومعرّف التبرع، والضيف
// بكود الدفع، والحكيم بموافقة المتبرع. targetCaseId للتحويل بس.
public record SurplusRedirectRequest(Guid? DonationId, string? PaymentCode, Guid TargetCaseId);
public record SurplusRefundRequest(Guid? DonationId, string? PaymentCode);

public static class DonationEndpoints
{
    public static void MapDonationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/donations");

        // تبرع ضيف من غير تسجيل: المبلغ، والحالة اختيارية (من غيرها تبرع عام
        // للصندوق العام)، والرد فيه الكود المرجعي اللي الضيف بيقوله للحكيم
        // عشان يطابق التحويل.
        // المسار عام ومحدود بمعدل طلبات لكل عنوان، ومفيش فيه أي بيانات شخصية.
        //
        // الطلب بيقبل شكلين:
        // • JSON: { amount, caseId? } (من غير إيصال). caseId اختياري.
        // • multipart/form-data: amount وcaseId وproofImage (اختياري، نفس اسم /fund)،
        //   و«receipt» مقبول كاسم بديل، ولو الاتنين موجودين proofImage هو اللي يتحفظ.
        //   الإيصال بيروح مع إنشاء التبرع نفسه، مش خطوة رفع منفصلة.
        // الحدود اللي الموبايل بيطبقها قبل الرفع (GET /api/settings/uploads) هي هي
        // اللي السيرفر بيرفض بيها: صورة ١.٢ ميجا، PDF ٥ ميجا، برسالة عربية واضحة.
        // الهيدر الاختياري X-Device-Id بيستخدم في السقف اليومي.
        group.MapPost("/guest", async (HttpRequest request, HttpContext http, ISender mediator, CancellationToken ct) =>
            {
                // الحالة اختيارية: Guid.Empty = تبرع عام للصندوق العام
                Guid caseId = Guid.Empty;
                decimal amount;
                string? purposeRaw = null;
                Guid? transferMethodId = null;
                var transferMethodInvalid = false;
                Guid? queueEntryId = null;
                var queueEntryIdInvalid = false;
                var alreadyPaid = false;
                FileModel? receipt = null;

                // multipart لو فيه إيصال، أو JSON لو التبرع من غير إيصال (زي B121)
                if (request.HasFormContentType)
                {
                    var form = await request.ReadFormAsync(ct);

                    Guid.TryParse(form["caseId"], out caseId);
                    decimal.TryParse(form["amount"], NumberStyles.Number, CultureInfo.InvariantCulture, out amount);
                    purposeRaw = form["purpose"].ToString();
                    transferMethodId = ParseTransferMethodId(
                        form["transferMethodId"].ToString(), out transferMethodInvalid);
                    queueEntryId = ParseQueueEntryId(form["queueEntryId"].ToString(), out queueEntryIdInvalid);
                    alreadyPaid = bool.TryParse(form["alreadyPaid"], out var paid) && paid;

                    // proofImage هو الاسم اللي الموبايل بيبعته (ونفس اسم /fund)،
                    // وreceipt اسم بديل مقبول. لو الاتنين موجودين، proofImage بيكسب.
                    var uploaded = form.Files.GetFile("proofImage") ?? form.Files.GetFile("receipt");
                    if (uploaded is { Length: > 0 })
                        receipt = new FileModel(uploaded.OpenReadStream(), uploaded.FileName, uploaded.ContentType);
                }
                else
                {
                    var body = await request.ReadFromJsonAsync<GuestDonateRequestDto>(ct);
                    caseId = body?.CaseId ?? Guid.Empty;
                    amount = body?.Amount ?? 0;
                    purposeRaw = body?.Purpose;
                    transferMethodId = body?.TransferMethodId;
                    queueEntryId = body?.QueueEntryId;
                    alreadyPaid = body?.AlreadyPaid ?? false;
                }

                // بصمة تقنية (هاش) للسقف اليومي: العنوان، ومعرّف الجهاز لو الموبايل بعته
                var fingerprint = GuestFingerprint.Compute(
                    http.Connection.RemoteIpAddress?.ToString(),
                    http.Request.Headers["X-Device-Id"].FirstOrDefault());

                // الإيصال اختياري: الطلب من غيره بيروح للكوماند القديم زي ما هو
                // الغرض زي ما الضيف اختاره من كارت نوع التبرع؛ غير المعروف
                // بيترفض بدل ما يتسجل صدقة/عام بصمت
                if (transferMethodInvalid)
                    return Results.Json(
                        Result<GuestDonationResponseDto>.Failure(
                            TransferMethodSelection.InvalidError,
                            TransferMethodSelection.InvalidMessage),
                        statusCode: StatusCodes.Status400BadRequest);

                if (queueEntryIdInvalid)
                    return Results.Json(
                        Result<GuestDonationResponseDto>.Failure(
                            "QUEUE_ENTRY_INVALID", "معرّف مكان الطابور مش صالح."),
                        statusCode: StatusCodes.Status400BadRequest);

                if (!DonationPurposeParser.TryParse(purposeRaw, out var purpose))
                    return Results.Json(
                        Result<GuestDonationResponseDto>.Failure(
                            DonationPurposeParser.InvalidPurpose,
                            DonationPurposeParser.InvalidPurposeMessage),
                        statusCode: StatusCodes.Status400BadRequest);

                var idempotencyKey = request.Headers["Idempotency-Key"].FirstOrDefault();
                var guestDeviceHash = GuestFingerprint.ComputeDevice(
                    http.Request.Headers["X-Device-Id"].FirstOrDefault());
                var result = receipt is null
                    ? await mediator.Send(new GuestDonateCommand(caseId, amount, fingerprint, idempotencyKey, purpose,
                        transferMethodId, queueEntryId, alreadyPaid, guestDeviceHash), ct)
                    : await mediator.Send(new GuestDonateWithReceiptCommand(caseId, amount, fingerprint, receipt, idempotencyKey, purpose,
                        transferMethodId, queueEntryId, alreadyPaid, guestDeviceHash), ct);

                if (result.IsSuccess)
                    return Results.Ok(result);

                // السقف اليومي: وقت الانتظار الحقيقي من الـhandler بيطلع
                // هيدر Retry-After في الرد نفسه (مش في الجسم بس)، زي
                // حد الساعة بالظبط، عشان الموبايل يقراه من مكان واحد.
                if (result.Errors?.FirstOrDefault() == GuestDonateCommandHandler.TooMany
                    && result.RetryAfterSeconds is { } retryAfterSeconds)
                    http.Response.Headers.RetryAfter =
                        Math.Max(1, retryAfterSeconds).ToString();

                // أكواد واضحة للموبايل: 404 مش موجودة، 409 مقفولة، 429 محاولات كتير، 400 مدخلات
                return result.Errors?.FirstOrDefault() switch
                {
                    GuestDonateCommandHandler.CaseNotFound =>
                        Results.Json(result, statusCode: StatusCodes.Status404NotFound),
                    GuestDonateCommandHandler.CaseNotOpen =>
                        Results.Json(result, statusCode: StatusCodes.Status409Conflict),
                    "NOT_YOUR_TURN" =>
                        Results.Json(result, statusCode: StatusCodes.Status409Conflict),
                    "CASE_COMPLETED" =>
                        Results.Json(result, statusCode: StatusCodes.Status409Conflict),
                    GuestDonateCommandHandler.TooMany =>
                        Results.Json(result, statusCode: StatusCodes.Status429TooManyRequests),
                    _ => Results.Json(result, statusCode: StatusCodes.Status400BadRequest)
                };
            })
            .AllowAnonymous()
            .RequireRateLimiting("guest-donation")
            .DisableAntiforgery()
            .WithName("GuestDonate");

        // «أثري» للزائر: تبرعات الجهاز ده بس، بالهيدر X-Device-Id ومن غير توكن.
        // الهيدر إجباري: من غيره الهوية تبقى عنوان الشبكة، وساعتها ممكن نعرض
        // تبرعات ناس تانية على نفس الشبكة.
        group.MapGet("/guest-mine", async (HttpRequest request, HttpContext http, ISender mediator, CancellationToken ct) =>
            {
                var deviceId = request.Headers["X-Device-Id"].FirstOrDefault();

                if (string.IsNullOrWhiteSpace(deviceId))
                    return Results.BadRequest(Result<GuestDonationHistoryDto>.Failure(
                        GetGuestDonationsQueryHandler.DeviceRequired,
                        "لازم الهيدر X-Device-Id عشان نعرض تبرعات الجهاز ده."));

                // بصمة الجهاز (الأساس)، وبصمة العنوان+الجهاز كاحتياطي للتبرعات القديمة
                var deviceHash = GuestFingerprint.ComputeDevice(deviceId);
                var fingerprint = GuestFingerprint.Compute(
                    http.Connection.RemoteIpAddress?.ToString(), deviceId);

                var result = await mediator.Send(new GetGuestDonationsQuery(deviceHash, fingerprint), ct);
                return Results.Ok(result);
            })
            .AllowAnonymous()
            .RequireRateLimiting("guest-history")
            .WithName("GetGuestDonations");

        // كود التبرع لصاحبه: التطبيق بيناديه بعد التبرع المسجل عشان يعرض
        // الكود زي ما بيعمل مع تبرع الضيف. صاحب التبرع بس (من التوكن).
        group.MapGet("/{id:guid}/code", [Authorize] async (Guid id, ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
            {
                var userIdClaim = user.FindFirstValue(ClaimTypes.NameIdentifier);
                if (string.IsNullOrEmpty(userIdClaim)) return Results.Unauthorized();

                var result = await mediator.Send(
                    new GetDonationReferenceCodeQuery(id, Guid.Parse(userIdClaim)), ct);

                if (result.IsSuccess)
                    return Results.Ok(result);

                return result.Errors?.FirstOrDefault() switch
                {
                    GetDonationReferenceCodeQueryHandler.NotFound =>
                        Results.Json(result, statusCode: StatusCodes.Status404NotFound),
                    GetDonationReferenceCodeQueryHandler.NotReady =>
                        Results.Json(result, statusCode: StatusCodes.Status409Conflict),
                    _ => Results.Json(result, statusCode: StatusCodes.Status400BadRequest)
                };
            })
            .WithName("GetDonationReferenceCode");

        // «تابع تبرعك»: المستخدم بيكتب الكود المرجعي اللي خده بعد التبرع،
        // وبيرجعله حاله تبرعه ووصل لفين. بدون توكن — الكود نفسه هو المفتاح —
        // والرد مفيهوش أي بيانات شخصية (شوف DonationTrackingDto).
        // الكود قصير، فالحد على المحاولات هو الحماية من التخمين.
        group.MapGet("/track", async ([FromQuery] string? code, ISender mediator, CancellationToken ct) =>
            {
                var result = await mediator.Send(new TrackDonationByCodeQuery(code), ct);

                if (result.IsSuccess)
                    return Results.Ok(result);

                return result.Errors?.FirstOrDefault() switch
                {
                    TrackDonationByCodeQueryHandler.CodeNotFound =>
                        Results.Json(result, statusCode: StatusCodes.Status404NotFound),
                    _ => Results.Json(result, statusCode: StatusCodes.Status400BadRequest)
                };
            })
            .AllowAnonymous()
            .RequireRateLimiting("donation-track")
            .WithName("TrackDonationByCode");

        // رفع إيصال التحويل بكود التبرع بدل التوكن: الضيف معندوش حساب، والكود
        // هو المفتاح الوحيد اللي معاه. نفس شكل رد الإيصال بالتوكن بالظبط
        // (Result<string> والملف هو data)، عشان كود الموبايل يفضل مسار واحد.
        // الحماية: صور بس بفحص بصمة، سقف ١.٢ ميجا، إيصال واحد لكل تبرع،
        // والتبرع لازم يكون مالي ولسه مستني المراجعة، ومحدود المعدل بالـIP.
        group.MapPost("/track/{code}/receipt", async (string code, IFormFileCollection files, ISender mediator, CancellationToken ct) =>
            {
                // اسم الحقل مش مهم: بناخد أول ملف في الطلب، زي رفع الإيصال
                // بالتوكن بالظبط، فالموبايل بيبعت نفس الحقل (receipt).
                var file = files.FirstOrDefault();
                if (file == null || file.Length == 0)
                    return Results.Json(
                        Result<string>.Failure(
                            UploadDonationReceiptByCodeCommandHandler.ReceiptMissing,
                            "ملف الإيصال مطلوب."),
                        statusCode: StatusCodes.Status400BadRequest);

                var command = new UploadDonationReceiptByCodeCommand(
                    code,
                    new FileModel(file.OpenReadStream(), file.FileName, file.ContentType));

                var result = await mediator.Send(command, ct);

                if (result.IsSuccess) return Results.Ok(result);

                return result.Errors?.FirstOrDefault() switch
                {
                    UploadDonationReceiptByCodeCommandHandler.CodeInvalid =>
                        Results.Json(result, statusCode: StatusCodes.Status400BadRequest),
                    UploadDonationReceiptByCodeCommandHandler.CodeNotFound =>
                        Results.Json(result, statusCode: StatusCodes.Status404NotFound),
                    UploadDonationReceiptByCodeCommandHandler.ReceiptAlreadyUploaded =>
                        Results.Json(result, statusCode: StatusCodes.Status409Conflict),
                    UploadDonationReceiptByCodeCommandHandler.ReceiptNotAllowed =>
                        Results.Json(result, statusCode: StatusCodes.Status409Conflict),
                    UploadDonationReceiptByCodeCommandHandler.ReceiptMissing =>
                        Results.Json(result, statusCode: StatusCodes.Status400BadRequest),
                    UploadDonationReceiptByCodeCommandHandler.ReceiptUnsupported =>
                        Results.Json(result, statusCode: StatusCodes.Status415UnsupportedMediaType),
                    UploadDonationReceiptByCodeCommandHandler.ReceiptTooLarge =>
                        Results.Json(result, statusCode: StatusCodes.Status413PayloadTooLarge),
                    _ => Results.Json(result, statusCode: StatusCodes.Status400BadRequest)
                };
            })
            .AllowAnonymous()
            .DisableAntiforgery()
            .RequireRateLimiting("donation-receipt-upload")
            .WithName("UploadDonationReceiptByCode");

        // Existing Financial Donation
        group.MapPost("/", [Authorize] async (HttpRequest request, IFormCollection form, ClaimsPrincipal user, ISender mediator) =>
        {
            var donorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var amount = decimal.Parse(form["amount"]!);
            var caseIdStr = form["caseId"].ToString();
            Guid? caseId = string.IsNullOrEmpty(caseIdStr) ? null : Guid.Parse(caseIdStr);
            
            // إيصال التحويل إجباري من الأول مع طلب الدفع. الموبايل الحالي
            // بيبعت صورة الإيصال في proofImage وPDF في receipt، فغياب
            // receipt بيخلي proofImage هو الإيصال (مش إثبات منفصل)،
            // ووجود receipt بيخلي proofImage إثبات منفصل زي ما هو.
            var file = form.Files.GetFile("proofImage");
            var proofModel = file == null
                ? null
                : new FileModel(file.OpenReadStream(), file.FileName, file.ContentType);

            var receipt = form.Files.GetFile("receipt");
            var receiptUpload = receipt == null
                ? null
                : new FileModel(receipt.OpenReadStream(), receipt.FileName, receipt.ContentType);

            var (fileModel, receiptModel) =
                RegisteredDonationFiles.Resolve(proofModel, receiptUpload);

            // اختياري: افتراضياً الاسم ظاهر، ولو isAnonymous=true بيتحجب عن الناس
            var isAnonymous = bool.TryParse(form["isAnonymous"], out var anon) && anon;

            // غرض التبرع زي ما اختاره المتبرع؛ غير المعروف بيترفض بدل ما
            // يتحول صدقة بصمت ويتوجّه لخزنة غلط
            if (!DonationPurposeParser.TryParse(form["purpose"].ToString(), out var purpose))
                return Results.Json(
                    Result<Guid>.Failure(
                        DonationPurposeParser.InvalidPurpose,
                        DonationPurposeParser.InvalidPurposeMessage),
                    statusCode: StatusCodes.Status400BadRequest);

            var transferMethodId = ParseTransferMethodId(
                form["transferMethodId"].ToString(), out var transferMethodInvalid);
            if (transferMethodInvalid)
                return Results.Json(
                    Result<Guid>.Failure(
                        TransferMethodSelection.InvalidError, TransferMethodSelection.InvalidMessage),
                    statusCode: StatusCodes.Status400BadRequest);

            var queueEntryId = ParseQueueEntryId(form["queueEntryId"].ToString(), out var queueEntryIdInvalid);
            var alreadyPaid = bool.TryParse(form["alreadyPaid"], out var paidFlag) && paidFlag;
            if (queueEntryIdInvalid)
                return Results.Json(
                    Result<Guid>.Failure("QUEUE_ENTRY_INVALID", "معرّف مكان الطابور مش صالح."),
                    statusCode: StatusCodes.Status400BadRequest);

            var command = new DonateCommand(donorId, amount, caseId, fileModel, isAnonymous, purpose, receiptModel,
                request.Headers["Idempotency-Key"].FirstOrDefault(), transferMethodId, queueEntryId, alreadyPaid);
            
            var result = await mediator.Send(command);
            return Results.Ok(result);
        })
        .DisableAntiforgery();

        // In-Kind Pledge
        group.MapPost("/pledge", [Authorize] async (HttpRequest http, [FromBody] PledgeRequestDto request, ClaimsPrincipal user, ISender mediator) =>
        {
            var donorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var command = new PledgeInKindDonationCommand(donorId, request.CaseId, request.CaseItemId,request.Quantity, request.Condition, request.EvidencePhotoUrl, request.IsAnonymous,
                http.Headers["Idempotency-Key"].FirstOrDefault());
            var result = await mediator.Send(command);
            return Results.Ok(result);
        })
        .WithName("PledgeInKind");
        
        group.MapPost("/cancel-pledge", async ([FromBody] CancelPledgeRequest body, ClaimsPrincipal user, ISender mediator) =>
            {
                var donorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

                // صاحب التعهد بيتحدد من التوكن، والفحص جوه الـ handler
                var command = new CancelPledgeInKindDonationCommand(body.PledgeId, body.CaseId, body.CaseItemId, body.Quantity, donorId);
                var result = await mediator.Send(command);

                if (!result.IsSuccess && result.Errors?.Contains(CaseAccess.ForbiddenError) == true)
                    return Results.Forbid();

                return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result.Errors);
            })
            .RequireAuthorization();

        // Donate to General Fund
        group.MapPost("/fund", [Authorize] async (HttpRequest request, IFormCollection form, ClaimsPrincipal user, ISender mediator) =>
        {
            var donorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var amount = decimal.Parse(form["amount"]!);
            Guid? caseId = Guid.TryParse(form["caseId"], out var parsedCaseId) ? parsedCaseId : null;

            // الغرض هو اللي بيحدد الخزنة، وغير المعروف بيترفض بدل ما
            // يتحول صدقة بصمت. خانة category القديمة مبقتش بتتقري أصلاً.
            if (!DonationPurposeParser.TryParse(form["purpose"].ToString(), out var purpose))
                return Results.Json(
                    Result<Guid>.Failure(
                        DonationPurposeParser.InvalidPurpose,
                        DonationPurposeParser.InvalidPurposeMessage),
                    statusCode: StatusCodes.Status400BadRequest);
            
            // إيصال التحويل إجباري من الأول مع طلب الدفع، ونفس عقد
            // مسار الحالة: الموبايل الحالي بيبعت صورة الإيصال في
            // proofImage وPDF في receipt، فغياب receipt بيخلي
            // proofImage هو الإيصال، ووجوده بيخليه إثبات منفصل.
            var file = form.Files.GetFile("proofImage");
            var proofModel = file == null
                ? null
                : new FileModel(file.OpenReadStream(), file.FileName, file.ContentType);

            var receipt = form.Files.GetFile("receipt");
            var receiptUpload = receipt == null
                ? null
                : new FileModel(receipt.OpenReadStream(), receipt.FileName, receipt.ContentType);

            var (fileModel, receiptModel) =
                RegisteredDonationFiles.Resolve(proofModel, receiptUpload);

            var isAnonymous = bool.TryParse(form["isAnonymous"], out var anon) && anon;

            var transferMethodId = ParseTransferMethodId(
                form["transferMethodId"].ToString(), out var transferMethodInvalid);
            if (transferMethodInvalid)
                return Results.Json(
                    Result<Guid>.Failure(
                        TransferMethodSelection.InvalidError, TransferMethodSelection.InvalidMessage),
                    statusCode: StatusCodes.Status400BadRequest);

            var queueEntryId = ParseQueueEntryId(form["queueEntryId"].ToString(), out var queueEntryIdInvalid);
            var alreadyPaid = bool.TryParse(form["alreadyPaid"], out var paidFlag) && paidFlag;
            if (queueEntryIdInvalid)
                return Results.Json(
                    Result<Guid>.Failure("QUEUE_ENTRY_INVALID", "معرّف مكان الطابور مش صالح."),
                    statusCode: StatusCodes.Status400BadRequest);

            var command = new DonateToFundCommand(donorId, caseId, amount, fileModel, isAnonymous, purpose, receiptModel,
                request.Headers["Idempotency-Key"].FirstOrDefault(), transferMethodId, queueEntryId, alreadyPaid);
            
            var result = await mediator.Send(command);
            return Results.Ok(result);
        })
        .DisableAntiforgery()
        .WithName("DonateToFund");

        // Confirm Delivery (Hakim/Researcher)
        group.MapPatch("/{caseItemId:guid}/confirm-delivery", [Authorize(Roles = "Hakim,Researcher")] async (Guid caseItemId, IFormCollection form, ClaimsPrincipal user, ISender mediator) =>
        {
            var lat = double.Parse(form["latitude"]!);
            var lon = double.Parse(form["longitude"]!);
            var deliveredQuantity = int.Parse(form["deliveredQuantity"]!);
            var proofFile = form.Files.GetFile("deliveryPhoto");

            if (proofFile == null) return Results.BadRequest("Delivery photo is required.");

            var fileModel = new FileModel(proofFile.OpenReadStream(), proofFile.FileName, proofFile.ContentType);
            var confirmedByUserId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var command = new ConfirmDeliveryCommand
            {
                CaseItemId = caseItemId,
                DeliveredQuantity = deliveredQuantity,
                Latitude = lat,
                Longitude = lon,
                DeliveryPhoto = fileModel,
                ConfirmedByUserId = confirmedByUserId,
                ConfirmedByRole = user.IsInRole(CaseAccess.HakimRole) ? CaseAccess.HakimRole : CaseAccess.ResearcherRole
            };
            
            var result = await mediator.Send(command);

            if (!result.IsSuccess && result.Errors?.Contains(CaseAccess.ForbiddenError) == true)
                return Results.Forbid();

            return Results.Ok(result);
        })
        .DisableAntiforgery()
        .WithName("ConfirmDelivery");

        group.MapPatch("/{id:guid}/verify", [Authorize(Roles = "Hakim")] async (Guid id, ISender mediator) =>
        {
            var result = await mediator.Send(new VerifyDonationCommand(id));
            return Results.Ok(result);
        })
        .WithName("VerifyDonation");

        // رفض طلب الدفع نهائي وبسبب مكتوب إلزامي (قرار 10):
        // القابل للإصلاح بيروح للتعليق مش للرفض
        group.MapPatch("/{id:guid}/reject", [Authorize(Roles = "Hakim")] async (Guid id, [FromQuery] string? reason, ISender mediator) =>
        {
            var result = await mediator.Send(new RejectDonationCommand(id, reason));
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("RejectDonation");

        // تعليق عملية الدفع لنقص مرفقات (خيار ثالث للحكيم):
        // سبب/ناقص مكتوب إلزامي، والمبلغ يفضل محجوز، ومهلة
        // إكمال 72 ساعة وبعدها بترجع للحكيم من غير رفض تلقائي
        group.MapPatch("/{id:guid}/suspend", [Authorize(Roles = "Hakim")] async (Guid id, [FromQuery] string? reason, ISender mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new SuspendDonationCommand(id, reason), ct);
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result);
        })
        .WithName("SuspendDonation");

        // تمديد الحكيم ثابت +72 ساعة من لحظة التمديد (قرار 7).
        // باراميتر hours القديم بيتقبل للتوافق وبيتتجاهل.
        group.MapPatch("/{id:guid}/extend", [Authorize(Roles = "Hakim")] async (Guid id, [FromQuery] int? hours, ISender mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new ExtendDonationDeadlineCommand(id, hours ?? 72), ct);
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result.Errors);
        })
        .WithName("ExtendDonationDeadline");

        // ───────── صفحة تبرعات الحكيم ─────────

        // قائمة شاملة للتبرعات المالية (على حالة أو عامة) بفلترة وبحث
        // وترقيم، وملخص على كل التبرعات. الحكيم بس، والباحث مالوش وصول.
        // الرد هو الشكل نفسه من غير غلاف: { items, page, pageSize,
        // totalCount, summary }، وحالة أو غرض غلط بيرجعوا 400.
        group.MapGet("/admin", [Authorize(Roles = "Hakim")] async (
            [FromQuery] string? status,
            [FromQuery] string? purpose,
            [FromQuery] bool? generalOnly,
            [FromQuery] string? search,
            [FromQuery] int? page,
            [FromQuery] int? pageSize,
            ClaimsPrincipal user,
            ISender mediator,
            CancellationToken ct) =>
        {
            var requesterIdClaim = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(requesterIdClaim, out var requesterId))
                return Results.Unauthorized();

            var result = await mediator.Send(new GetAdminDonationsQuery(
                requesterId,
                status,
                purpose,
                generalOnly ?? false,
                search,
                page ?? 1,
                pageSize ?? GetAdminDonationsQueryHandler.DefaultPageSize), ct);

            if (!result.IsSuccess && result.Errors?.Contains(CaseAccess.ForbiddenError) == true)
                return Results.Forbid();

            return result.IsSuccess
                ? Results.Ok(result.Data)
                : Results.BadRequest(result.Errors);
        })
        .WithName("GetAdminDonations");

        // ───────── التبرعات المالية المستنية قرار الحكيم ─────────

        // قائمة التبرعات المالية اللي لسه Pending، سواء على حالة أو على الصندوق
        group.MapGet("/pending", [Authorize(Roles = "Hakim")] async (ISender mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new GetPendingDonationsQuery(), ct);
            return Results.Ok(result);
        })
        .WithName("GetPendingDonations");

        // ───────── التعهدات العينية المستنية قرار الحكيم ─────────

        // قائمة التعهدات العينية اللي لسه Pending مستنية قرار الحكيم، من غير مهلة إلغاء تلقائي
        group.MapGet("/pending-pledges", [Authorize(Roles = "Hakim")] async (ISender mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new GetPendingPledgesQuery(), ct);
            return Results.Ok(result);
        })
        .WithName("GetPendingPledges");

        // ───────── صفحة تعهدات الحكيم ─────────

        // قائمة شاملة للتعهدات العينية بحالاتها كلها (المنتظر مكانه صفحة
        // المراجعة)، الأحدث أولاً، وبفلتر حالة اختياري. الحكيم بس،
        // والباحث مالوش وصول. الرد قائمة AdminPledgeDto من غير غلاف،
        // وحالة غلط بترجع 400.
        group.MapGet("/admin-pledges", [Authorize(Roles = "Hakim")] async (
            [FromQuery] string? status,
            ClaimsPrincipal user,
            ISender mediator,
            CancellationToken ct) =>
        {
            var requesterIdClaim = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(requesterIdClaim, out var requesterId))
                return Results.Unauthorized();

            var result = await mediator.Send(
                new GetAdminPledgesQuery(requesterId, status), ct);

            if (!result.IsSuccess && result.Errors?.Contains(CaseAccess.ForbiddenError) == true)
                return Results.Forbid();

            return result.IsSuccess
                ? Results.Ok(result.Data)
                : Results.BadRequest(result.Errors);
        })
        .WithName("GetAdminPledges");

        // قبول التعهد: بيحجز الكمية في البند ويحوّل الحالة لـ Verified
        group.MapPatch("/pledges/{id:guid}/accept", [Authorize(Roles = "Hakim")] async (Guid id, ISender mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new AcceptPledgeCommand(id), ct);
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result.Errors);
        })
        .WithName("AcceptPledge");

        // رفض التعهد: مفيش كمية محجوزة ترجع.
        // reason اختياري في الـ query (?reason=...) وبيوصل للمتعهد، والنداء القديم
        // من غير reason شغال زي ما هو.
        group.MapPatch("/pledges/{id:guid}/reject", [Authorize(Roles = "Hakim")] async (Guid id, [FromQuery] string? reason, ISender mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new RejectPledgeCommand(id, reason), ct);
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result.Errors);
        })
        .WithName("RejectPledge");

        // إلغاء الحكيم لتعهد مقبول: الكمية المحجوزة بتتحرر وترجع مفتوحة
        // لغيره، والمتعهد بيوصله إشعار بالسبب. نفس شكل الرفض بالظبط
        // (PATCH + reason في الـ query + Result<bool> أو 400 بقائمة
        // أخطاء) بس السبب هنا إلزامي، والتعهد لازم يكون مقبولًا
        // (Verified) — المعلّق مكانه الرفض اللي فوق.
        group.MapPatch("/pledges/{id:guid}/cancel-accepted", [Authorize(Roles = "Hakim")] async (Guid id, [FromQuery] string? reason, ISender mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new CancelAcceptedPledgeCommand(id, reason), ct);
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result.Errors);
        })
        .WithName("CancelAcceptedPledge");

        // المتعهد بيرفع صورة إثبات التعهد بعد قبول الحكيم.
        // multipart بصورة واحدة، وصاحب التعهد بيتحدد من التوكن.
        group.MapPost("/pledges/{id:guid}/proof", [Authorize] async (Guid id, IFormFileCollection files, ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
        {
            var donorIdClaim = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(donorIdClaim)) return Results.Unauthorized();

            var photo = files.FirstOrDefault();
            if (photo == null || photo.Length == 0)
                return Results.BadRequest(new[] { "صورة الإثبات مطلوبة." });

            var command = new SubmitPledgeProofCommand(
                id,
                Guid.Parse(donorIdClaim),
                new FileModel(photo.OpenReadStream(), photo.FileName, photo.ContentType));

            var result = await mediator.Send(command, ct);
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result.Errors);
        })
        .DisableAntiforgery()
        .WithName("SubmitPledgeProof");

        // إيصال التبرع المالي (اختياري): المتبرع بيرفعه أو يستبدله قبل المراجعة.
        // multipart بملف واحد، وصاحب التبرع بيتحدد من التوكن.
        group.MapPost("/{id:guid}/receipt", [Authorize] async (Guid id, IFormFileCollection files, ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
        {
            var donorIdClaim = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(donorIdClaim)) return Results.Unauthorized();

            var file = files.FirstOrDefault();
            if (file == null || file.Length == 0)
                return Results.BadRequest(new[] { "ملف الإيصال مطلوب." });

            var command = new UploadDonationReceiptCommand(
                id,
                Guid.Parse(donorIdClaim),
                new FileModel(file.OpenReadStream(), file.FileName, file.ContentType));

            var result = await mediator.Send(command, ct);
            return result.IsSuccess ? Results.Ok(result) : Results.BadRequest(result.Errors);
        })
        .DisableAntiforgery()
        .WithName("UploadDonationReceipt");

        // ───────── حسم الفائض ─────────
        // الفائض اتسجل على المنصة بكود دفع لما التأكيد وصل بعد ما
        // حد دفع قبله والمتبقي ما كفاش، في أي نسبة من الحالة.
        // المتبرع يختار: تحويل لحالة تانية مشابهة بموافقته، أو
        // طلب استرداد يتابعه الحكيم بالكود. المسجل بالتوكن،
        // والضيف بكود الدفع (محدود المعدل زي المتابعة بالكود).
        group.MapPost("/surplus/redirect", async (
            [FromBody] SurplusRedirectRequest body, HttpRequest request,
            ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
        {
            var donorId = Guid.TryParse(
                user.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed)
                ? parsed : (Guid?)null;
            var result = await mediator.Send(new RedirectSurplusDonationCommand(
                body.DonationId, body.PaymentCode, body.TargetCaseId,
                donorId, user.IsInRole(CaseAccess.HakimRole),
                GuestFingerprint.ComputeDevice(
                    request.Headers["X-Device-Id"].FirstOrDefault())), ct);
            return SurplusResult(result);
        })
        .AllowAnonymous()
        .RequireRateLimiting("donation-track")
        .WithName("RedirectSurplusDonation");

        group.MapPost("/surplus/refund-request", async (
            [FromBody] SurplusRefundRequest body,
            ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
        {
            var donorId = Guid.TryParse(
                user.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed)
                ? parsed : (Guid?)null;
            var result = await mediator.Send(new RequestSurplusRefundCommand(
                body.DonationId, body.PaymentCode,
                donorId, user.IsInRole(CaseAccess.HakimRole)), ct);
            return SurplusResult(result);
        })
        .AllowAnonymous()
        .RequireRateLimiting("donation-track")
        .WithName("RequestSurplusRefund");

        // الحكيم أكّد إن مبلغ الفائض رجع للمتبرع بره التطبيق:
        // السجل بيقفل وبيخرج من طابور المراجعة، من غير دفع إلكتروني.
        group.MapPatch("/{id:guid}/surplus/refunded", [Authorize(Roles = "Hakim")]
            async (Guid id, ISender mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new MarkSurplusRefundedCommand(id), ct);
            return SurplusResult(result);
        })
        .WithName("MarkSurplusRefunded");

        group.MapGet("/my-history", [Authorize] async (ClaimsPrincipal user, ISender mediator) =>
        {
            var donorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await mediator.Send(new GetDonorHistoryQuery(donorId));
            return Results.Ok(result);
        })
        .WithName("GetMyDonationHistory");
        
        // ملخص تبرعات المستخدم بالغرض — لشاشة «أثري»
        group.MapGet("/my-summary-by-purpose", [Authorize] async (ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
            {
                var donorId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
                var result = await mediator.Send(new GetMyDonationSummaryQuery(donorId), ct);
                return Results.Ok(result);
            })
            .WithName("GetMyDonationSummary");

        // تقرير الخزاين: كل خزنة لوحدها، والزكاة منفصلة عن التشغيل — الحكيم بس
        group.MapGet("/funds-report", [Authorize(Roles = "Hakim")] async (ISender mediator, CancellationToken ct) =>
            {
                var result = await mediator.Send(new GetFundsReportQuery(), ct);
                return Results.Ok(result);
            })
            .WithName("GetFundsReport");

        group.MapGet("/my-pledges", [Authorize] async (ClaimsPrincipal user, ISender mediator, CancellationToken ct) =>
        {
            var userIdClaim = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            
            if (string.IsNullOrEmpty(userIdClaim))
                return Results.Unauthorized();

            var userId = Guid.Parse(userIdClaim);
            
            var result = await mediator.Send(new GetMyPledgesQuery(userId), ct);
            
            return Results.Ok(result);
        });
    }

    // قناة الدفع المختارة من الفورم: فاضية بتوصل للـhandler وبيترفض الطلب
    // بـTRANSFER_METHOD_REQUIRED، وموجودة بس مش Guid صالح = طلب غلط بيترفض
    // بـTRANSFER_METHOD_INVALID بدل ما يتسجل من غير قناة.
    // مكان الطابور من الفورم: فاضي = تأكيد من غير مكان (مقبول فوق
    // العتبة)، وموجود بس مش Guid صالح = طلب غلط بيترفض.
    // أكواد حسم الفائض بحالات HTTP واضحة للموبايل
    private static IResult SurplusResult(Result<SurplusResolutionDto> result)
    {
        if (result.IsSuccess)
            return Results.Ok(result);
        return result.Errors?.FirstOrDefault() switch
        {
            SurplusCommandHandler.NotFound =>
                Results.Json(result, statusCode: StatusCodes.Status404NotFound),
            SurplusCommandHandler.Forbidden =>
                Results.Json(result, statusCode: StatusCodes.Status403Forbidden),
            SurplusCommandHandler.AlreadyResolved
                or SurplusCommandHandler.TargetNotOpen
                or SurplusCommandHandler.AmountExceedsTarget
                or SurplusCommandHandler.TargetQueueActive =>
                Results.Json(result, statusCode: StatusCodes.Status409Conflict),
            _ => Results.Json(result, statusCode: StatusCodes.Status400BadRequest)
        };
    }

    private static Guid? ParseQueueEntryId(string? raw, out bool invalid)
    {
        invalid = false;
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        if (Guid.TryParse(raw.Trim(), out var id) && id != Guid.Empty)
            return id;

        invalid = true;
        return null;
    }

    private static Guid? ParseTransferMethodId(string? raw, out bool invalid)
    {
        invalid = false;
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        if (Guid.TryParse(raw.Trim(), out var id) && id != Guid.Empty)
            return id;

        invalid = true;
        return null;
    }
}

