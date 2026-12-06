using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Interfaces.Services;

public interface IPhoneVerificationService
{
    // هل التحقق من رقم الهاتف عبر Firebase مطلوب عند التسجيل (Firebase:RequireRegisterVerification)
    bool IsRequired { get; }

    // يتحقق من Firebase ID Token ومن أن رقم الهاتف داخله يطابق الرقم المُسجَّل به
    Task<Result<string>> VerifyAsync(string? firebaseIdToken, string phoneNumber);
}
