using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Common.Uploads;
using Tawasol.Application.DTOs.Users;
using Tawasol.Application.Features.Notifications.ReviewQueue;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Users.Commands.SubmitIdentity;

// نفس منظومة الإيصالات (B123): البصمة هي اللي بتحدد النوع والامتداد،
// والحد بيتحدد من النوع الحقيقي. الاختلاف الوحيد: صورة البطاقة صورة بس، مش PDF.
public class SubmitIdentityCommandHandler(
    IUserRepository userRepository,
    IFileService fileService,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService,
    IReviewQueueNotifier? reviewQueueNotifier = null)
    : IRequestHandler<SubmitIdentityCommand, Result<SubmitIdentityResponseDto>>
{
    // مجلد خاص لصور البطاقات، منفصل عن receipts وcases
    public const string IdentityFolder = "identity";

    // أكواد الأخطاء اللي الـendpoint بيحوّلها لكود HTTP واضح
    public const string UserNotFound = "USER_NOT_FOUND";
    public const string UnderReview = "IDENTITY_UNDER_REVIEW";
    public const string AlreadyVerified = "IDENTITY_ALREADY_VERIFIED";
    public const string InvalidRequest = "IDENTITY_INVALID_REQUEST";
    public const string ImageInvalid = "IDENTITY_IMAGE_INVALID";
    public const string NotAnImage = "IDENTITY_IMAGE_NOT_IMAGE";

    private static readonly string[] ImageContentTypes = { "image/jpeg", "image/png" };

    public async Task<Result<SubmitIdentityResponseDto>> Handle(SubmitIdentityCommand request, CancellationToken ct)
    {
        var user = await userRepository.GetByIdAsync(request.UserId, ct);
        if (user is null)
            return Result<SubmitIdentityResponseDto>.Failure(UserNotFound, "المستخدم مش موجود.");

        // الحالة بتتفحص قبل ما الملف يتحفظ، عشان مايتسابش ملف يتيم على السيرفر
        if (user.IdentityStatus == UserIdentityStatus.Pending)
            return Result<SubmitIdentityResponseDto>.Failure(UnderReview,
                "صورة البطاقة مستنية مراجعة الحكيم، مش هينفع ترفع غيرها دلوقتي.");

        if (user.IdentityStatus == UserIdentityStatus.Verified)
            return Result<SubmitIdentityResponseDto>.Failure(AlreadyVerified,
                "هويتك متأكدة بالفعل.");

        SavedFile saved;
        try
        {
            saved = await fileService.SaveSniffedFileAsync(
                request.Image.Stream, request.Image.FileName, IdentityFolder, ct);
        }
        catch (DomainException ex)
        {
            return Result<SubmitIdentityResponseDto>.Failure(ImageInvalid, UploadErrors.ToArabic(ex));
        }

        // البصمة بتقبل PDF كمان (زي الإيصالات)؛ صورة البطاقة لازم تكون صورة
        if (!ImageContentTypes.Contains(saved.ContentType, StringComparer.OrdinalIgnoreCase))
        {
            fileService.DeleteFile(saved.Path);
            return Result<SubmitIdentityResponseDto>.Failure(NotAnImage,
                "صورة البطاقة لازم تكون صورة JPG أو PNG.");
        }

        // الصورة القديمة (بعد رفض) بتتشال بعد ما الجديدة اتحفظت بنجاح
        var previousImage = user.IdentityImageUrl;

        user.SubmitIdentity(saved.Path, saved.ContentType, DateTime.UtcNow);
        await unitOfWork.SaveChangesAsync(ct);

        if (!string.IsNullOrEmpty(previousImage) && previousImage != saved.Path)
            fileService.DeleteFile(previousImage);

        await caseUpdateService.NotifyIdentitySubmittedAsync(user.Id, user.IdentityStatus.ToString());

        // هوية بانتظار مراجعة الحكيم: محفوظ وبادج فورًا، وpush مجمّع
        if (reviewQueueNotifier is not null)
            await reviewQueueNotifier.RefreshHakimQueueAsync(ct);

        return Result<SubmitIdentityResponseDto>.Success(
            new SubmitIdentityResponseDto(user.Id, user.IdentityStatus.ToString()));
    }
}
