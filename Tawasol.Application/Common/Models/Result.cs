namespace Tawasol.Application.Common.Models;

// Non-generic base Result class for failures without data
public class Result
{
    public bool IsSuccess { get; protected set; }
    public string Message { get; protected set; } = string.Empty;
    public List<string>? Errors { get; protected set; }

    protected Result(bool isSuccess, string message, List<string>? errors)
    {
        IsSuccess = isSuccess;
        Message = message;
        Errors = errors;
    }

    public static Result Failure(List<string> errors, string message = "فشلت العملية")
    {
        return new Result(false, message, errors);
    }

    public static Result Failure(string error, string message = "فشلت العملية")
    {
        return new Result(false, message, new List<string> { error });
    }
}

public class Result<T> : Result
{
    public T? Data { get; private set; }

    private protected Result(bool isSuccess, string message, T? data, List<string>? errors)
        : base(isSuccess, message, errors)
    {
        Data = data;
    }

    public static Result<T> Success(T data, string message = "تمت العملية بنجاح")
    {
        return new Result<T>(true, message, data, null);
    }

    // Overload Failure to return generic Result<T> for consistency, even if Data is default
    public new static Result<T> Failure(List<string> errors, string message = "فشلت العملية")
    {
        return new Result<T>(false, message, default, errors);
    }

    public new static Result<T> Failure(string error, string message = "فشلت العملية")
    {
        return new Result<T>(false, message, default, new List<string> { error });
    }
}

// رد تأكيد تبرع مسجل: Data بيفضل معرّف التبرع زي ما الموبايل
// الحالي بيقراه، وحقول الفائض بتطلع جنبه في نفس الرد عشان
// الموبايل يميّز بوضوح إن الدفعة اتسجلت فائض على المنصة بكود
// دفع (مش على الحالة) وسبب عدم التسجيل على الحالة واختياراته،
// من غير ما يخمّن من نص الرسالة.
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
}
