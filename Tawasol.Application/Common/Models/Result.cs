using System.Text.Json.Serialization;

namespace Tawasol.Application.Common.Models;

// Non-generic base Result class for failures without data
public class Result
{
    public bool IsSuccess { get; protected set; }
    public string Message { get; protected set; } = string.Empty;
    public List<string>? Errors { get; protected set; }

    // وقت الانتظار الحقيقي بالثواني لما الرفض بسبب حد معدل (429)،
    // زي السقف اليومي لتبرع الضيف. الـendpoint بيحوّله لهيدر
    // Retry-After في الرد، وبيفضل في الجسم كمان عشان الموبايل.
    // null في أي رد تاني، ومش بيظهر في الـJSON ساعتها.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? RetryAfterSeconds { get; protected set; }

    // كود خطأ ثابت اختياري (زي SESSION_EXPIRED) عشان العميل يفرّق بين
    // أسباب الفشل من غير تخمين من نص الرسالة. null في كل الردود القديمة،
    // ومش بيظهر في الـJSON ساعتها، فشكل الردود القائمة ما اتغيرش.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Code { get; protected set; }

    protected Result(bool isSuccess, string message, List<string>? errors, int? retryAfterSeconds = null, string? code = null)
    {
        IsSuccess = isSuccess;
        Message = message;
        Errors = errors;
        RetryAfterSeconds = retryAfterSeconds;
        Code = code;
    }

    public static Result Failure(List<string> errors, string message = "فشلت العملية", int? retryAfterSeconds = null, string? code = null)
    {
        return new Result(false, message, errors, retryAfterSeconds, code);
    }

    public static Result Failure(string error, string message = "فشلت العملية", int? retryAfterSeconds = null, string? code = null)
    {
        return new Result(false, message, new List<string> { error }, retryAfterSeconds, code);
    }
}

public class Result<T> : Result
{
    public T? Data { get; private set; }

    private protected Result(bool isSuccess, string message, T? data, List<string>? errors, int? retryAfterSeconds = null, string? code = null)
        : base(isSuccess, message, errors, retryAfterSeconds, code)
    {
        Data = data;
    }

    public static Result<T> Success(T data, string message = "تمت العملية بنجاح")
    {
        return new Result<T>(true, message, data, null);
    }

    // Overload Failure to return generic Result<T> for consistency, even if Data is default
    public new static Result<T> Failure(List<string> errors, string message = "فشلت العملية", int? retryAfterSeconds = null, string? code = null)
    {
        return new Result<T>(false, message, default, errors, retryAfterSeconds, code);
    }

    public new static Result<T> Failure(string error, string message = "فشلت العملية", int? retryAfterSeconds = null, string? code = null)
    {
        return new Result<T>(false, message, default, new List<string> { error }, retryAfterSeconds, code);
    }
}

// رد تأكيد طلب دفع مسجل (على حالة أو صندوق عام): Data بيفضل معرّف
// التبرع زي ما الموبايل الحالي بيقراه، وكل بيانات شاشة النجاح/
// محتاج-اختيار بتطلع جنبه في نفس الرد: المبلغ، الحالة/الغرض، قناة
// الدفع، الكود المرجعي، حالة الطلب، وبيانات المتابعة بالكود.
// Outcome بيفرّق الحالتين من غير تخمين من نص الرسالة:
// PendingHakimConfirmation = اتسجل على الحالة/الصندوق ومستني تأكيد
// الحكيم، وAwaitingDonorChoice = ما اتسجلش على الحالة المقصودة
// (اكتملت/حد دفع قبله/المبلغ أكبر من المتبقي) واتسجل على المنصة
// بكود ثابت محتاج اختيار المتبرع الصريح (تحويل لحالة مشابهة أو
// طلب استرداد)، من غير أي تحويل صامت.
public class DonationConfirmationResult : Result<Guid>
{
    public bool IsSurplus { get; private set; }
    public string? PaymentCode { get; private set; }
    public string? ReferenceCode { get; private set; }
    public string? SurplusReason { get; private set; }
    public string[]? SurplusOptions { get; private set; }
    public string? SurplusResolution { get; private set; }
    public Guid? SurplusIntendedCaseId { get; private set; }
    public Guid? CaseId { get; private set; }
    public bool IsTemporaryPendingConfirmation { get; private set; }

    // بيانات شاشة النجاح/الاختيار (إضافة على العقد الحالي، مفيش
    // حقل قديم اتشال أو اتغير معناه)
    public decimal Amount { get; private set; }
    // حالة الطلب: Pending طول ما هو مستني الحكيم/اختيار المتبرع
    public string Status { get; private set; } = string.Empty;
    // PendingHakimConfirmation / AwaitingDonorChoice
    public string Outcome { get; private set; } = string.Empty;
    public bool NeedsDonorChoice { get; private set; }
    // سبب عدم التسجيل على الحالة بكود ثابت (نفس SurplusReason):
    // CASE_COMPLETED / CASE_NOT_OPEN / AMOUNT_EXCEEDS_AVAILABLE /
    // TURN_EXPIRED / NOT_YOUR_TURN، وnull لو اتسجل عادي
    public string? ReasonCode { get; private set; }
    public string Purpose { get; private set; } = string.Empty;
    public string? CaseTitle { get; private set; }
    public string? SurplusIntendedCaseTitle { get; private set; }
    public Guid? TransferMethodId { get; private set; }
    public string? TransferMethodKind { get; private set; }
    public string? TransferMethodNumber { get; private set; }
    public string? TransferMethodRecipientName { get; private set; }
    public string? TransferMethodPaymentLink { get; private set; }
    public bool HasReceipt { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? ConfirmDeadline { get; private set; }
    // متابعة بالكود: نفس الكود المرجعي ومسار المتابعة الجاهز
    public string? TrackingCode { get; private set; }
    public string? TrackingPath { get; private set; }

    private DonationConfirmationResult(
        Guid donationId, string message, bool isSurplus,
        string? paymentCode, string? surplusReason,
        string[]? surplusOptions, string? surplusResolution,
        Guid? surplusIntendedCaseId, Guid? caseId,
        bool isTemporaryPendingConfirmation)
        : base(true, message, donationId, null)
    {
        IsSurplus = isSurplus;
        PaymentCode = paymentCode;
        ReferenceCode = paymentCode;
        SurplusReason = surplusReason;
        SurplusOptions = surplusOptions;
        SurplusResolution = surplusResolution;
        SurplusIntendedCaseId = surplusIntendedCaseId;
        CaseId = caseId;
        IsTemporaryPendingConfirmation = isTemporaryPendingConfirmation;
    }

    public static DonationConfirmationResult Confirmed(
        Guid donationId, string message, bool isSurplus,
        string? paymentCode, string? surplusReason,
        string[]? surplusOptions, string? surplusResolution,
        Guid? surplusIntendedCaseId, Guid? caseId,
        bool isTemporaryPendingConfirmation) => new(
            donationId, message, isSurplus, paymentCode, surplusReason,
            surplusOptions, surplusResolution, surplusIntendedCaseId,
            caseId, isTemporaryPendingConfirmation);

    // تعبئة بيانات شاشة النجاح/الاختيار من التبرع المسجل نفسه
    // (المبلغ/الغرض/القناة snapshot/الإيصال/المواعيد)، وعناوين
    // الحالة والحالة المقصودة من الـhandler اللي معاه الحالة.
    public DonationConfirmationResult WithPaymentDetails(
        Domain.Entities.Donation donation,
        string outcome,
        string? caseTitle,
        string? surplusIntendedCaseTitle)
    {
        Amount = donation.Amount ?? 0;
        Status = donation.Status.ToString();
        Outcome = outcome;
        NeedsDonorChoice = donation.IsSurplusAwaitingDecision;
        ReasonCode = NeedsDonorChoice ? donation.SurplusReason : null;
        Purpose = donation.DonationPurpose.ToString();
        CaseTitle = caseTitle;
        SurplusIntendedCaseTitle = surplusIntendedCaseTitle;
        TransferMethodId = donation.TransferMethodId;
        TransferMethodKind = donation.TransferMethodKind;
        TransferMethodNumber = donation.TransferMethodNumber;
        TransferMethodRecipientName = donation.TransferMethodRecipientName;
        TransferMethodPaymentLink = donation.TransferMethodPaymentLink;
        HasReceipt = !string.IsNullOrWhiteSpace(donation.ReceiptUrl);
        CreatedAt = donation.CreatedAt;
        ConfirmDeadline = donation.ConfirmDeadline;
        TrackingCode = donation.ReferenceCode;
        TrackingPath = string.IsNullOrWhiteSpace(donation.ReferenceCode)
            ? null
            : $"/api/donations/track?code={donation.ReferenceCode}";
        return this;
    }
}
