namespace Tawasol.Infrastructure.Identity;

// قفل داخلي مقسّم (striped) على هاش رمز التجديد: طلبات التجديد المتزامنة
// بنفس الرمز في نفس النسخة من التطبيق بتتصفّ واحد ورا التاني، فالقراءة
// ثم التدوير ما بيتداخلوش. ده مش بديل عن التحديث الشرطي في قاعدة البيانات
// (اللي بيغطي أكتر من نسخة شغالة)، هو طبقة أولى رخيصة بتقلل التصادم
// وبتخلي السلوك قابل للاختبار. عدد الشرائط ثابت فمفيش تسريب ذاكرة.
internal static class RefreshTokenConcurrencyGate
{
    private const int StripeCount = 64;

    private static readonly SemaphoreSlim[] Stripes = CreateStripes();

    public static async Task<IDisposable> AcquireAsync(string key, CancellationToken ct = default)
    {
        var stripe = Stripes[(uint)StringComparer.Ordinal.GetHashCode(key) % StripeCount];
        await stripe.WaitAsync(ct);
        return new StripeLease(stripe);
    }

    private static SemaphoreSlim[] CreateStripes()
    {
        var stripes = new SemaphoreSlim[StripeCount];
        for (var i = 0; i < StripeCount; i++) stripes[i] = new SemaphoreSlim(1, 1);
        return stripes;
    }

    private sealed class StripeLease(SemaphoreSlim stripe) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0) stripe.Release();
        }
    }
}
