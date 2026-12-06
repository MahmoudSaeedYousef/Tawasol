using FirebaseAdmin;
using FirebaseAdmin.Auth;
using Microsoft.Extensions.Configuration;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.Infrastructure.Services;

public class FirebasePhoneVerificationService(IConfiguration configuration) : IPhoneVerificationService
{
    public bool IsRequired => FirebaseSetup.IsRequired(configuration);

    public async Task<Result<string>> VerifyAsync(string? firebaseIdToken, string phoneNumber)
    {
        if (!IsRequired) return Result<string>.Success(phoneNumber);

        if (string.IsNullOrWhiteSpace(firebaseIdToken))
            return Result<string>.Failure("Phone verification token is required", "Phone verification required");

        if (FirebaseApp.DefaultInstance == null)
            return Result<string>.Failure("Phone verification is not available", "Phone verification unavailable");

        FirebaseToken decoded;
        try
        {
            // يتحقق من التوقيع والانتهاء والجمهور (project id) والمُصدر
            decoded = await FirebaseAuth.DefaultInstance.VerifyIdTokenAsync(firebaseIdToken);
        }
        catch (Exception ex) when (ex is FirebaseAuthException or ArgumentException)
        {
            return Result<string>.Failure("Invalid or expired verification token", "Phone verification failed");
        }

        // الرمز يجب أن يكون حديثاً (افتراضياً 10 دقائق) حتى لا يُعاد استخدام رمز قديم
        var maxAgeMinutes = configuration.GetValue("Firebase:MaxTokenAgeMinutes", 10);
        var ageSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - decoded.IssuedAtTimeSeconds;
        if (ageSeconds > maxAgeMinutes * 60L)
            return Result<string>.Failure("Verification token is too old", "Phone verification failed");

        if (!decoded.Claims.TryGetValue("phone_number", out var claim) || claim is not string tokenPhone
            || string.IsNullOrWhiteSpace(tokenPhone))
            return Result<string>.Failure("Verification token has no phone number", "Phone verification failed");

        if (!SamePhone(tokenPhone, phoneNumber))
            return Result<string>.Failure("Verified phone number does not match", "Phone verification failed");

        return Result<string>.Success(tokenPhone);
    }

    // +201033187700 و 01033187700 رقم واحد: نقارن الأرقام فقط بعد حذف الأصفار الأولى، ونقبل التطابق بالنهاية (9 أرقام فأكثر)
    private static bool SamePhone(string a, string b)
    {
        var x = Digits(a);
        var y = Digits(b);
        if (x.Length == 0 || y.Length == 0) return false;
        if (x == y) return true;
        var (shorter, longer) = x.Length <= y.Length ? (x, y) : (y, x);
        return shorter.Length >= 9 && longer.EndsWith(shorter, StringComparison.Ordinal);
    }

    private static string Digits(string s) => new string(s.Where(char.IsDigit).ToArray()).TrimStart('0');
}
