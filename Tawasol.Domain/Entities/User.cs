using Microsoft.AspNetCore.Identity;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Domain.Entities;

public class User : IdentityUser<Guid>
{
    public string FullName { get; private set; } = string.Empty;
    public int Points { get; private set; }
    public int VerifiedDeliveriesCount { get; private set; }
    public string? DeviceToken { get; private set; }

    // سويتش «الإشعارات» في حسابي والإعدادات: تفضيل على الحساب نفسه مش على
    // الجهاز، فإطفاؤه من أي جهاز بيوقف الـpush عن الحساب كله. الافتراضي
    // مفعّل، والحسابات القديمة بتاخد true من الـmigration.
    public bool NotificationsEnabled { get; private set; } = true;

    // لغة الواجهة المحفوظة على الحساب (ar افتراضيًا أو en): الموبايل
    // بيزامنها مع اختيار الإعدادات، ونصوص الإشعارات بتتكتب بيها.
    // الحسابات القديمة بتاخد ar من الـmigration لحد أول مزامنة.
    public string PreferredLanguage { get; private set; } = UserLanguage.Arabic;
    // تفضيلات الإشعارات المفصلة على الحساب: كتم لكل تصنيف، ساعات
    // هدوء بيختارها المستخدم (الافتراضي 12 بالليل ل8 الصبح بتوقيت
    // القاهرة، وبداية = نهاية معناها الهدوء مقفول)، وفوري أو ملخص.
    // الحرج مالوش سويتش تصنيف: ما بيُكتمش إلا بالسويتش العام فوق.
    // كل ده بيحكم الـpush الخارجي بس؛ المحفوظ والبادج دايمًا موجودين.
    public bool NotificationPersonalEnabled { get; private set; } = true;
    public bool NotificationRemindersEnabled { get; private set; } = true;
    public bool NotificationReviewQueueEnabled { get; private set; } = true;
    public bool NotificationGeneralEnabled { get; private set; } = true;
    public int NotificationQuietStartHour { get; private set; } = 0;
    public int NotificationQuietEndHour { get; private set; } = 8;
    public NotificationDeliveryMode NotificationDeliveryMode { get; private set; }
        = NotificationDeliveryMode.Instant;
    public bool IsActive { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private User() : base() { }

    public User(string fullName, string phoneNumber) : base()
    {
        if (string.IsNullOrWhiteSpace(fullName))
            throw new DomainException("Full name is required.");
        if (string.IsNullOrWhiteSpace(phoneNumber))
            throw new DomainException("Phone number is required.");

        Id = Guid.NewGuid();
        FullName = fullName;

        // Identity يعتمد على UserName وPhoneNumber: رقم الهاتف هو اسم المستخدم للدخول
        PhoneNumber = phoneNumber;
        UserName = phoneNumber;

        Points = 0;
        VerifiedDeliveriesCount = 0;
        IsActive = true;
        CreatedAt = DateTime.UtcNow;
    }

    public void UpdateDeviceToken(string token)
    {
        DeviceToken = token;
    }

    public void SetNotificationsEnabled(bool enabled)
    {
        NotificationsEnabled = enabled;
    }

    // أي قيمة مش معروفة بتتطبيع للعربي، فاللغة المحفوظة دايمًا ar أو en.
    public void SetPreferredLanguage(string? language)
    {
        PreferredLanguage = UserLanguage.Normalize(language);
    }

    // التصنيف ده مسموح له push؟ الحرج دايمًا أيوه من ناحية التصنيف،
    // والسويتش العام هو اللي ممكن يوقفه.
    public bool IsNotificationCategoryEnabled(NotificationCategory category) =>
        category switch
        {
            NotificationCategory.Critical => true,
            NotificationCategory.Personal => NotificationPersonalEnabled,
            NotificationCategory.Reminders => NotificationRemindersEnabled,
            NotificationCategory.ReviewQueue => NotificationReviewQueueEnabled,
            _ => NotificationGeneralEnabled
        };

    public void SetNotificationPreferences(
        bool enabled,
        bool personalEnabled,
        bool remindersEnabled,
        bool reviewQueueEnabled,
        bool generalEnabled,
        int quietStartHour,
        int quietEndHour,
        NotificationDeliveryMode deliveryMode)
    {
        if (quietStartHour is < 0 or > 23 || quietEndHour is < 0 or > 23)
            throw new DomainException("ساعات الهدوء لازم تكون من 0 ل23.");

        NotificationsEnabled = enabled;
        NotificationPersonalEnabled = personalEnabled;
        NotificationRemindersEnabled = remindersEnabled;
        NotificationReviewQueueEnabled = reviewQueueEnabled;
        NotificationGeneralEnabled = generalEnabled;
        NotificationQuietStartHour = quietStartHour;
        NotificationQuietEndHour = quietEndHour;
        NotificationDeliveryMode = deliveryMode;
    }

    // الخروج من جهاز: توكن الإشعارات بيتمسح عشان الجهاز ما يفضلش يستقبل
    // إشعارات الحساب اللي صاحبه خرج منه (بمبالغ وأسباب رفض) لحد ما حساب
    // تاني يسجّل توكنه. لو الجهاز اللي بيخرج بعت توكنه والمتخزن غيره
    // (جهاز تاني سجّل بعده) بنسيب المتخزن: الخروج من جهاز ما يسكّتش التاني.
    // من غير توكن مبعوت بنمسح على طول، الخصوصية قبل الإشعار، والجهاز
    // التاني هيسجّل توكنه من جديد عند أول دخول.
    public bool ClearDeviceToken(string? deviceToken = null)
    {
        if (DeviceToken == null) return false;
        if (!string.IsNullOrWhiteSpace(deviceToken) &&
            !string.Equals(DeviceToken, deviceToken.Trim(), StringComparison.Ordinal))
            return false;

        DeviceToken = null;
        return true;
    }

    // تعديل بيانات الحساب من لوحة الحكيم. رقم الموبايل هو اسم الدخول، فبيتغير معاه.
    public void UpdateProfile(string fullName, string phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            throw new DomainException("Full name is required.");
        if (string.IsNullOrWhiteSpace(phoneNumber))
            throw new DomainException("Phone number is required.");

        FullName = fullName.Trim();
        PhoneNumber = phoneNumber.Trim();
        UserName = phoneNumber.Trim();
    }

    // مكان المستخدم: المحافظة والقرية/المركز. اختيارية، وبترجع في /me عشان
    // فلتر «قريب منك» في الموبايل. الحسابات القديمة فاضية وبتفضل شغالة،
    // والتسجيل القديم اللي مابيبعتش الحقول دي بيعمل حساب عادي زي الأول.
    public string? Governorate { get; private set; }
    public string? Village { get; private set; }

    public void SetPlace(string? governorate, string? village)
    {
        Governorate = PlaceName.Normalize(governorate, "المحافظة");
        Village = PlaceName.Normalize(village, "القرية");
    }

    public string GetTitle()
    {
        return Points switch
        {
            <= 100 => "جار الخير",
            <= 500 => "سند القرية",
            _ => "كريم القرية"
        };
    }

    public void AddPoints(int amount)
    {
        if (amount < 0) throw new DomainException("Points cannot be negative.");
        Points += amount;
    }

    public void IncrementVerifiedDeliveries()
    {
        VerifiedDeliveriesCount++;
    }

    // ===== تأكيد الهوية (صورة البطاقة) =====
    // إجباري قبل إرسال أول حالة، والمراجعة للحكيم.
    public UserIdentityStatus IdentityStatus { get; private set; } = UserIdentityStatus.NotSubmitted;

    // مسار صورة البطاقة (/uploads/identity/<guid>.<ext>) ونوعها الحقيقي.
    // الصورة خاصة: الحكيم وصاحبها بس (FileAccessService)، ومش بتظهر في أي رد.
    // بعد اعتماد الهوية المرجع بيتمسح من هنا والملف بيتحذف من التخزين،
    // زي ما نص الخصوصية المنشور بيقول؛ اللي بيفضل هو حالة الاعتماد ووقته ومراجعه بس.
    public string? IdentityImageUrl { get; private set; }
    public string? IdentityImageContentType { get; private set; }

    public DateTime? IdentitySubmittedAt { get; private set; }
    public DateTime? IdentityReviewedAt { get; private set; }
    public Guid? IdentityReviewedBy { get; private set; }
    public string? IdentityRejectedReason { get; private set; }

    public bool IsIdentityVerified => IdentityStatus == UserIdentityStatus.Verified;

    // رفع صورة البطاقة: من NotSubmitted أو بعد رفض. اللي مستني المراجعة أو المؤكد
    // مايقدروش يستبدلوا الصورة، عشان الحكيم مايوافقش على صورة غير اللي شافها.
    public void SubmitIdentity(string imageUrl, string contentType, DateTime submittedAt)
    {
        if (IdentityStatus == UserIdentityStatus.Pending)
            throw new DomainException("صورة البطاقة مستنية مراجعة الحكيم، مش هينفع ترفع غيرها دلوقتي.");

        if (IdentityStatus == UserIdentityStatus.Verified)
            throw new DomainException("هويتك متأكدة بالفعل.");

        if (string.IsNullOrWhiteSpace(imageUrl))
            throw new DomainException("مسار صورة البطاقة مطلوب.");

        if (string.IsNullOrWhiteSpace(contentType))
            throw new DomainException("نوع صورة البطاقة مطلوب.");

        IdentityImageUrl = imageUrl.Trim();
        IdentityImageContentType = contentType.Trim();
        IdentitySubmittedAt = submittedAt;
        IdentityStatus = UserIdentityStatus.Pending;

        // الرفض القديم بيتشال مع الصورة الجديدة
        IdentityRejectedReason = null;
        IdentityReviewedAt = null;
        IdentityReviewedBy = null;
    }

    // قرار الحكيم: موافقة أو رفض بسبب مكتوب إلزامي (قرار 17)
    public void ReviewIdentity(bool approved, string? rejectionReason, Guid reviewerId, DateTime reviewedAt)
    {
        if (IdentityStatus != UserIdentityStatus.Pending)
            throw new DomainException("مفيش صورة بطاقة مستنية مراجعة.");

        if (reviewerId == Guid.Empty)
            throw new DomainException("مراجع الهوية مطلوب.");
        if (!approved && string.IsNullOrWhiteSpace(rejectionReason))
            throw new DomainException("سبب رفض الهوية لازم يتكتب.");

        IdentityReviewedAt = reviewedAt;
        IdentityReviewedBy = reviewerId;

        if (approved)
        {
            IdentityStatus = UserIdentityStatus.Verified;
            IdentityRejectedReason = null;

            // الاعتماد بيخلّص الغرض من الصورة: المرجع بيتمسح في نفس الحفظ،
            // والملف نفسه بيتحذف من التخزين عن طريق طابور الحذف في الـhandler.
            // الرفض على العكس بيحتفظ بالصورة لحد ما المستخدم يرفع غيرها،
            // وساعتها القديمة بتتشال (SubmitIdentityCommandHandler).
            IdentityImageUrl = null;
            IdentityImageContentType = null;
            return;
        }

        IdentityStatus = UserIdentityStatus.Rejected;
        IdentityRejectedReason = rejectionReason!.Trim();
    }

    // ===== موافقة الحكيم على التسجيل =====
    // مفيش OTP (قرار محمود 2026-12-19): التسجيل المباشر بيفتح الحساب
    // في حالة انتظار موافقة الحكيم. الحسابات القائمة قبل الميزة
    // Approved من الـmigration، والافتراضي هنا Approved عشان أي
    // إنشاء داخلي (بذرة الحكيم مثلًا) ما يتحبسش في الانتظار؛ مسار
    // التسجيل العام بس هو اللي بيحط PendingApproval صراحة.
    // المنتظر يتصفح ويتبرع كضيف بس: لا إنشاء حالة ولا تعهد عيني
    // ولا تبرع مالي مسجل حتى الموافقة (فرض في الـhandlers).
    public UserRegistrationStatus RegistrationStatus { get; private set; }
        = UserRegistrationStatus.Approved;
    public DateTime? RegistrationReviewedAt { get; private set; }
    public Guid? RegistrationReviewedBy { get; private set; }
    public string? RegistrationRejectedReason { get; private set; }

    public bool IsRegistrationApproved =>
        RegistrationStatus == UserRegistrationStatus.Approved;

    public void MarkRegistrationPending()
    {
        RegistrationStatus = UserRegistrationStatus.PendingApproval;
        RegistrationReviewedAt = null;
        RegistrationReviewedBy = null;
        RegistrationRejectedReason = null;
    }

    // قرار الحكيم: موافقة، أو رفض بسبب مكتوب إلزامي. الرفض مش
    // نهائي من جهة الحكيم: يقدر يعيد اعتماد المرفوض بعدين، لكن
    // المعتمد ما بيترفضش من هنا (الإيقاف له مساره).
    public void ReviewRegistration(bool approved, string? rejectionReason, Guid reviewerId, DateTime reviewedAt)
    {
        if (RegistrationStatus == UserRegistrationStatus.Approved)
            throw new DomainException("الحساب ده معتمد بالفعل.");
        if (reviewerId == Guid.Empty)
            throw new DomainException("مراجع طلب التسجيل مطلوب.");
        if (!approved && string.IsNullOrWhiteSpace(rejectionReason))
            throw new DomainException("سبب رفض طلب التسجيل مطلوب.");

        RegistrationReviewedAt = reviewedAt;
        RegistrationReviewedBy = reviewerId;

        if (approved)
        {
            RegistrationStatus = UserRegistrationStatus.Approved;
            RegistrationRejectedReason = null;
            return;
        }

        RegistrationStatus = UserRegistrationStatus.Rejected;
        RegistrationRejectedReason = rejectionReason!.Trim();
    }

    // ===== النشاط والتعطيل =====
    // آخر نشاط: بيتحدث عند الدخول الناجح وتجديد التوكن. null = مفيش نشاط مسجل.
    public DateTime? LastActiveAt { get; private set; }

    // تعطيل الحساب من لوحة الحكيم: وقت التعطيل والسبب (اختياري) بيتحفظوا معاه،
    // وبيتشالوا لما الحساب يرجع شغال.
    public DateTime? SuspendedAt { get; private set; }
    public string? SuspensionReason { get; private set; }

    public void MarkActive(DateTime at)
    {
        LastActiveAt = at;
    }

    public void Suspend(string? reason, DateTime at)
    {
        IsActive = false;
        SuspendedAt = at;
        SuspensionReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }

    // رجوع الحساب شغال: سبب التعطيل ووقته بيتشالوا
    public void Reactivate()
    {
        IsActive = true;
        SuspendedAt = null;
        SuspensionReason = null;
    }

    public void Deactivate()
    {
        IsActive = false;
    }

    // ===== حذف الحساب بطلب صاحبه =====
    // طلب موثّق بكلمة السر: الحساب يتوقف فوراً، والحذف النهائي (إخفاء
    // الهوية) بعد 30 يوم ثابتة. أثناء المهلة يقدر صاحبه يلغي الطلب بعد
    // دخول موثّق، والدخول ده مقيّد لمسار الإلغاء بس (وسيط الحماية في الـAPI).
    public const int AccountDeletionGraceDays = 30;

    public DateTime? DeletionRequestedAt { get; private set; }
    public DateTime? ScheduledDeletionAt { get; private set; }

    // وقت تنفيذ الحذف النهائي وإخفاء الهوية. الصف نفسه بيفضل كشاهد قبر
    // مجهول عشان السجلات المالية والحالات المربوطة بيه ما تتكسرش، لكن
    // من غير أي بيانات شخصية ولا وسيلة دخول.
    public DateTime? DeletedAt { get; private set; }

    public bool IsDeletionPending => DeletionRequestedAt.HasValue && !DeletedAt.HasValue;
    public bool IsDeleted => DeletedAt.HasValue;

    // بدء الطلب: إيقاف فوري ومسح توكن الإشعارات، والجدولة بعد 30 يوم.
    // الطلب المتكرر أثناء المهلة ما بيحرّكش الميعاد الأصلي.
    public void RequestDeletion(DateTime nowUtc)
    {
        if (IsDeleted)
            throw new DomainException("الحساب محذوف بالفعل.");
        if (IsDeletionPending)
            return;

        DeletionRequestedAt = nowUtc;
        ScheduledDeletionAt = nowUtc.AddDays(AccountDeletionGraceDays);
        IsActive = false;
        DeviceToken = null;
    }

    // إلغاء الطلب قبل التنفيذ: الحساب يرجع شغال زي ما كان. الطلب ما
    // بيبدأش أصلاً على حساب معطّل من الحكيم، فالإرجاع هنا آمن.
    public void CancelDeletion()
    {
        if (!IsDeletionPending)
            throw new DomainException("مفيش طلب حذف حساب قائم.");

        DeletionRequestedAt = null;
        ScheduledDeletionAt = null;
        IsActive = true;
    }

    // التنفيذ النهائي: كل البيانات الشخصية ووسائل الدخول بتتمسح، والاسم
    // والرقم بيتبدلوا ببديل مجهول فريد، فالرقم الأصلي يتحرر لإعادة
    // الاستخدام من غير ما يربط الحساب الجديد بالقديم. السجلات المالية
    // والحالات بتفضل مربوطة بالصف ده كهوية مجهولة.
    public void Anonymize(DateTime nowUtc)
    {
        if (IsDeleted)
            return;

        var placeholder = "deleted-" + Id.ToString("N")[..12];

        FullName = "حساب محذوف";
        PhoneNumber = placeholder;
        UserName = placeholder;
        NormalizedUserName = placeholder.ToUpperInvariant();
        Email = null;
        NormalizedEmail = null;
        EmailConfirmed = false;
        PhoneNumberConfirmed = false;
        PasswordHash = null;
        SecurityStamp = Guid.NewGuid().ToString();
        ConcurrencyStamp = Guid.NewGuid().ToString();
        TwoFactorEnabled = false;
        LockoutEnd = null;
        AccessFailedCount = 0;

        Points = 0;
        VerifiedDeliveriesCount = 0;
        DeviceToken = null;
        Governorate = null;
        Village = null;
        LastActiveAt = null;
        SuspendedAt = null;
        SuspensionReason = null;
        IsActive = false;

        IdentityStatus = UserIdentityStatus.NotSubmitted;
        IdentityImageUrl = null;
        IdentityImageContentType = null;
        IdentitySubmittedAt = null;
        IdentityReviewedAt = null;
        IdentityReviewedBy = null;
        IdentityRejectedReason = null;

        RegistrationReviewedAt = null;
        RegistrationReviewedBy = null;
        RegistrationRejectedReason = null;

        DeletedAt = nowUtc;
    }

    // صورة بطاقة مرفوضة عدّت مدة الاحتفاظ: المرجع بيتمسح من هنا والملف
    // بيتحذف من التخزين عن طريق طابور الحذف في الخدمة المنفذة. الحالة
    // وسبب الرفض بيفضلوا، والمستخدم يقدر يرفع صورة جديدة في أي وقت.
    public string? ClearRejectedIdentityImage()
    {
        if (IdentityStatus != UserIdentityStatus.Rejected)
            return null;

        var path = IdentityImageUrl;
        IdentityImageUrl = null;
        IdentityImageContentType = null;
        return path;
    }

    public void Activate()
    {
        IsActive = true;
    }
}
