using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Uploads;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Application.Features.Donations.Commands.UploadDonationReceiptByCode;

public class UploadDonationReceiptByCodeCommandHandler(
    IDonationRepository donationRepository,
    IFileService fileService,
    IUnitOfWork unitOfWork,
    IReviewQueueNotifier? reviewQueueNotifier = null,
    ICaseUpdateService? caseUpdateService = null)
    : IRequestHandler<UploadDonationReceiptByCodeCommand, Result<string>>
{
    // أكواد ثابتة، عشان الـendpoint يرد 400/404/409/413/415 برسايل واضحة
    public const string CodeInvalid = "REFERENCE_CODE_INVALID";
    public const string CodeNotFound = "REFERENCE_CODE_NOT_FOUND";
    public const string ReceiptAlreadyUploaded = "RECEIPT_ALREADY_UPLOADED";
    public const string ReceiptNotAllowed = "RECEIPT_NOT_ALLOWED";
    public const string ReceiptMissing = "RECEIPT_MISSING";
    public const string ReceiptUnsupported = "RECEIPT_UNSUPPORTED_TYPE";
    public const string ReceiptTooLarge = "RECEIPT_TOO_LARGE";

    public async Task<Result<string>> Handle(
        UploadDonationReceiptByCodeCommand request, CancellationToken ct)
    {
        // نفس تحقق الأبجدية اللي البحث بيستخدمه: الغلط في الشكل 400،
        // والكود السليم اللي مش موجود 404
        if (!GuestReferenceCode.IsValid(request.Code))
            return Result<string>.Failure(
                CodeInvalid, "الكود لازم يكون من ٦ لـ ٨ حروف أو أرقام، من غير 0 و1 وO وI.");

        var code = GuestReferenceCode.Normalize(request.Code!);

        // نسخة متتبعة: إحنا هنعدّل الإيصال ونحفظ
        var donation = await donationRepository.GetTrackedByReferenceCodeAsync(code, ct);

        if (donation is null)
            return Result<string>.Failure(
                CodeNotFound, "مفيش تبرع بالكود ده. راجع الكود وجرب تاني.");

        var wasSuspended = donation.IsSuspended;

        // الفحص كله قبل أي حفظ: لو الطلب مرفوض مايفضلش ملف يتيم على السيرفر.
        // الرفع بالكود ما بيستبدلش إيصال موجود إلا لو العملية معلّقة
        // من الحكيم والمطلوب مرفق جديد يكمل الناقص.
        if (!string.IsNullOrWhiteSpace(donation.ReceiptUrl) && !wasSuspended)
            return Result<string>.Failure(
                ReceiptAlreadyUploaded, "الإيصال مرفوع بالفعل للتبرع ده، ومش بيتبدّل بالكود.");

        try
        {
            donation.EnsureCanSetReceiptByCode();
        }
        catch (DomainException ex)
        {
            return Result<string>.Failure(ReceiptNotAllowed, UploadErrors.ToArabic(ex));
        }

        // صور بس، والبصمة هي الحكم: اسم الملف والـContent-Type اللي جايين من
        // الموبايل مش مؤثرين، وملف مش صورة بيترفض قبل الحفظ
        var detected = await FileSignature.DetectAsync(request.File.Stream, ct);
        if (detected is null || !IsImage(detected.Value.Extension))
            return Result<string>.Failure(
                ReceiptUnsupported, "الإيصال لازم يكون صورة JPG أو PNG.");

        SavedFile saved;
        try
        {
            saved = await fileService.SaveSniffedFileAsync(
                request.File.Stream, request.File.FileName, "receipts", ct);
        }
        catch (DomainException ex)
        {
            var message = UploadErrors.ToArabic(ex);
            return Result<string>.Failure(
                message.Contains("أقصى حجم", StringComparison.Ordinal)
                    ? ReceiptTooLarge
                    : ReceiptUnsupported,
                message);
        }

        try
        {
            donation.SetReceiptByCode(saved.Path, saved.ContentType, DateTime.UtcNow);
        }
        catch (DomainException ex)
        {
            // الملف اتحفظ والفحص رفض بعد كده: بنمسحه عشان مايفضلش ملف يتيم
            fileService.DeleteFile(saved.Path);
            return Result<string>.Failure(ReceiptNotAllowed, UploadErrors.ToArabic(ex));
        }

        await unitOfWork.SaveChangesAsync(ct);

        // إشارة لحظية للحكيم وصاحب الطلب (لو مسجل) ومتابع الكود
        if (caseUpdateService is not null)
            await caseUpdateService.NotifyDonationReceiptUploadedAsync(
                donation.CaseId, donation.Id, donation.DonorId, wasSuspended);

        // إيصال الضيف وصل بالكود: التبرع جاهز لمراجعة الحكيم مجمّعًا
        if (reviewQueueNotifier is not null)
            await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

        return Result<string>.Success(saved.Path, wasSuspended
            ? "اترفع المرفق الجديد ورجع طلب الدفع للحكيم يراجعه."
            : "تم رفع الإيصال.");
    }

    private static bool IsImage(string extension) =>
        extension is ".jpg" or ".jpeg" or ".png";
}
