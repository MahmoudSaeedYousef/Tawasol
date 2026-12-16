namespace Tawasol.Domain.Entities;

public class RefreshToken
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }
    public DateTime ExpiresAt { get; private set; }
    public DateTime? RevokedAt { get; private set; }

    // عائلة الجلسة: ثابتة طوال عمر جلسة دخول واحدة على جهاز واحد،
    // وكل تدوير بيصدر صف جديد بنفس العائلة. الدخول الجديد = عائلة جديدة.
    // nullable عشان الصفوف اللي اتكتبت قبل الـmigration (الـbackfill
    // بيملاها بـId، والكود بيتعامل مع null كأنها Id).
    public Guid? FamilyId { get; private set; }

    // هاش معرّف الجهاز اللي التطبيق بيولّده مرة واحدة. الربط لين:
    // اختلافه ما بيرفضش التجديد لوحده، بس بيتسجل وبيستخدم في قرار
    // إعادة الاستخدام وفي إبطال جهاز بعينه.
    public string? DeviceIdHash { get; private set; }

    // سلسلة التدوير داخل العائلة
    public Guid? ParentTokenId { get; private set; }
    public Guid? ReplacedByTokenId { get; private set; }

    // سقف العائلة المطلق: بيورث في كل تدوير وما بيمتدش
    public DateTime? AbsoluteExpiresAt { get; private set; }

    // آخر تجديد ناجح بالصف ده
    public DateTime? LastUsedAt { get; private set; }

    public RefreshTokenRevocationReason? RevokedReason { get; private set; }

    private RefreshToken() { }

    // رمز قائم/قديم: عائلة لوحده وسقفه المطلق هو انتهاؤه الحالي
    public RefreshToken(Guid userId, string tokenHash, DateTime expiresAt)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        TokenHash = tokenHash;
        CreatedAt = DateTime.UtcNow;
        ExpiresAt = expiresAt;
        FamilyId = Id;
        AbsoluteExpiresAt = expiresAt;
    }

    public RefreshToken(
        Guid userId,
        string tokenHash,
        DateTime expiresAt,
        Guid familyId,
        DateTime absoluteExpiresAt,
        Guid? parentTokenId = null,
        string? deviceIdHash = null,
        DateTime? lastUsedAt = null,
        Guid? id = null)
    {
        Id = id ?? Guid.NewGuid();
        UserId = userId;
        TokenHash = tokenHash;
        CreatedAt = DateTime.UtcNow;
        ExpiresAt = expiresAt;
        FamilyId = familyId;
        AbsoluteExpiresAt = absoluteExpiresAt;
        ParentTokenId = parentTokenId;
        DeviceIdHash = deviceIdHash;
        LastUsedAt = lastUsedAt;
    }

    // الصف نشط لو ما اتقفلش، ولسه ما وصلش انتهاءه الانزلاقي، ولسه
    // ما وصلش سقف عائلته المطلق.
    public bool IsActive =>
        RevokedAt == null
        && ExpiresAt > DateTime.UtcNow
        && (AbsoluteExpiresAt == null || AbsoluteExpiresAt > DateTime.UtcNow);

    public bool IsExpired(DateTime now) =>
        ExpiresAt <= now || (AbsoluteExpiresAt.HasValue && AbsoluteExpiresAt.Value <= now);

    // الإبطال القديم من غير سبب صريح: بيفضل شغال (إبطال إداري)
    public void Revoke() => Revoke(RefreshTokenRevocationReason.AdminRevoked, DateTime.UtcNow);

    // أول إبطال هو اللي بيتسجل: صف مدوّر ما بيتحولش لاشتباه إعادة استخدام
    public void Revoke(RefreshTokenRevocationReason reason, DateTime at)
    {
        if (RevokedAt != null) return;
        RevokedAt = at;
        RevokedReason = reason;
    }

    public void MarkReplacedBy(Guid newTokenId) => ReplacedByTokenId = newTokenId;

    public void MarkUsed(DateTime at) => LastUsedAt = at;

    // بيربط الجهاز بالعائلة أول مرة، وما بيغيّرش ربط قائم
    public void AttachDevice(string? deviceIdHash)
    {
        if (string.IsNullOrWhiteSpace(deviceIdHash)) return;
        DeviceIdHash ??= deviceIdHash;
    }
}
