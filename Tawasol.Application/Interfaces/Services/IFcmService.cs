namespace Tawasol.Application.Interfaces.Services;

public enum FcmSendOutcome
{
    Succeeded,
    Failed,

    // ما اتبعتش أصلًا: الإشعارات مقفولة على الحساب أو التوكن
    // مالوش صاحب. مش فشل مزوّد ومش بيتحسب في سقف الـpush.
    Skipped
}

/// <summary>
/// نتيجة محاولة إرسال واحدة، بدل الصمت القديم: عامل الـoutbox
/// بيبني عليها إعادة المحاولة بحدود، وتنظيف التوكن الميت،
/// وتسجيل كل محاولة بنتيجتها وسببها للقياس.
/// </summary>
public sealed record FcmSendResult(
    FcmSendOutcome Outcome,
    string? ProviderMessageId = null,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    bool IsRetryable = false,
    bool IsTokenInvalid = false)
{
    public bool Succeeded => Outcome == FcmSendOutcome.Succeeded;

    public static FcmSendResult Success(string? providerMessageId) =>
        new(FcmSendOutcome.Succeeded, ProviderMessageId: providerMessageId);

    public static FcmSendResult Skipped(string errorCode, string errorMessage) =>
        new(FcmSendOutcome.Skipped, ErrorCode: errorCode, ErrorMessage: errorMessage);

    public static FcmSendResult Failure(
        string errorCode, string? errorMessage,
        bool isRetryable = false, bool isTokenInvalid = false) =>
        new(FcmSendOutcome.Failed, ErrorCode: errorCode,
            ErrorMessage: errorMessage, IsRetryable: isRetryable,
            IsTokenInvalid: isTokenInvalid);
}

public interface IFcmService
{
    Task<FcmSendResult> SendNotificationAsync(
        string deviceToken, string title, string body,
        Dictionary<string, string>? data = null);
}
