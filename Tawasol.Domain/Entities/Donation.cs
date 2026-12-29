using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Domain.Entities;

public class Donation
{
    public Guid Id { get; private set; }

    // المتبرع المسجل. null = تبرع ضيف من غير حساب.
    public Guid? DonorId { get; private set; }

    // تبرع ضيف: من غير أي بيانات شخصية خالص (مفيش اسم ولا رقم).
    // القيمة دي هي اللي بتفرّق بين تبرع ضيف وبين سطر ناقص، وهي كمان اللي
    // بتستثنيه من عدد المتبرعين لحد ما الحكيم يأكده. مبلغه المعلق داخل
    // في إجمالي المتعهد بيه المعروض، لأنه بيقفل المتبقي في بوابة التعهد.
    public bool IsGuestDonation { get; private set; }

    // الكود المرجعي القصير لكل تبرع (ضيف أو مسجل): بيتقال للمتبرع بعد التبرع،
    // والحكيم بيطابق بيه التحويل في طابور المراجعة، والمتبرع بيرجع بيه للمنصة
    // يتابع تبرعه وصل لفين. التبرعات القديمة اتولدت لها أكواد في migration.
    public string? ReferenceCode { get; private set; }

    // مفتاح منع تكرار الإنشاء من العميل (مسبوق بنطاق صاحبه). null = طلب قديم
    // من غير مفتاح، وبيفضل شغال زي ما هو.
    public string? IdempotencyKey { get; private set; }

    public void SetIdempotencyKey(string? key) => IdempotencyKey = key;

    // بصمة تقنية للجهاز/العنوان (هاش مش بيانات شخصية، ومبتظهرش في أي رد):
    // بتمنع نفس الجهاز يعمل تبرعات ضيف بالمئات في يوم واحد.
    public string? GuestFingerprint { get; private set; }

    // بصمة الجهاز لوحده (هاش من X-Device-Id): بتفضل ثابتة مع تغيّر عنوان
    // الشبكة، فبيتعرف بيها على تبرعات الجهاز في شاشة «أثري». مش بيانات شخصية.
    public string? GuestDeviceHash { get; private set; }
    public DonationType Type { get; private set; }
    public DonationStatus Status { get; set; }
    public decimal? Amount { get; private set; }
    
    // Relations
    public Guid? CaseId { get; private set; }
    public Guid? CaseItemId { get; private set; }
    public Guid? WalletId { get; private set; }
    
    public string? ProofPictureUrl { get; private set; }

    // إيصال التحويل إجباري من الأول في طلب الدفع المالي (تصحيح
    // محمود 2026-12-19): مفيش مهلة على المتبرع، والحكيم يوافق أو
    // يرفض بسبب مكتوب أو يعلّق العملية لنقص مرفقات. الثوابت دي
    // لطلبات قديمة لسه من غير إيصال ولتمديد الحكيم الثابت.
    public const int ConfirmationWindowHours = 72;
    public const int FirstReminderAfterHours = 48;
    public const int FinalReminderAfterHours = 66;
    public const int ExtensionHours = 72;

    // مهلة إكمال المرفقات الناقصة في عملية معلّقة: 72 ساعة من
    // التعليق، وبعدها بترجع للحكيم (رفض/تمديد) بلا رفض تلقائي
    public const int CompletionWindowHours = 72;

    public string? ReceiptUrl { get; private set; }
    public string? ReceiptContentType { get; private set; }
    public DateTime? ReceiptUploadedAt { get; private set; }

    public DateTime CreatedAt { get; private set; }

    // آخر وقت للحكيم يأكد فيه التحويل (null = مفيش مهلة، زي التبرعات القديمة)
    public DateTime? ConfirmDeadline { get; private set; }

    // علامات التذكيرات، عشان كل تذكير يتبعت مرة واحدة بس
    public DateTime? ReminderSentAt { get; private set; }
    public DateTime? FinalReminderSentAt { get; private set; }

    // وقت آخر تمديد من الحكيم (ثابت +72 ساعة من لحظة التمديد)
    public DateTime? ExtendedAt { get; private set; }

    // تذكير الحكيم بعد رفع الإيصال اتبعت إمتى (مرة واحدة، وبيتصفر
    // مع التمديد). منفصل عن تذكيرات المتبرع قبل الإيصال.
    public DateTime? HakimReminderSentAt { get; private set; }

    // ===== تعليق عملية الدفع من الحكيم =====
    // خيار ثالث غير الموافقة والرفض: المرفقات ناقصة أو الإيصال
    // قديم، فالعملية بتتعلّق بسبب مكتوب والمبلغ يفضل محجوز طول
    // التعليق (الحالة بتفضل Pending فالحجز ما بيتحركش). المتبرع
    // يكمل برفع جديد فترجع للحكيم يؤكد أو يرفض.
    public string? SuspensionReason { get; private set; }
    public DateTime? SuspendedAtUtc { get; private set; }
    public DateTime? CompletionDeadlineUtc { get; private set; }
    public DateTime? CompletionReminderSentAtUtc { get; private set; }

    // مهلة الإكمال خلصت والطلب رجع للحكيم يحسمه (رفض/تمديد)
    public DateTime? SuspensionReturnedAtUtc { get; private set; }

    // المتبرع كمّل المرفقات برفع جديد بعد التعليق
    public DateTime? AttachmentsCompletedAtUtc { get; private set; }

    public bool IsSuspended =>
        Status == DonationStatus.Pending
        && SuspendedAtUtc.HasValue
        && !AttachmentsCompletedAtUtc.HasValue;

    public bool IsSuspensionOverdue(DateTime nowUtc) =>
        IsSuspended
        && CompletionDeadlineUtc.HasValue
        && nowUtc >= CompletionDeadlineUtc.Value;

    // سبب الرفض النهائي المكتوب من الحكيم
    public string? RejectionReason { get; private set; }

    // حساب المتبرع اتحذف وطلب الدفع لسه معلّق: الإيصال اتمسح مع
    // الحذف، فالطلب بيظهر للحكيم بحالة واضحة يحسمه بنفسه
    // (موافقة/رفض بسبب) بدل ما يفضل معلّق من غير صاحب (قرار 18)
    public DateTime? DonorDeletedAtUtc { get; private set; }

    public bool NeedsHakimSettlement =>
        Status == DonationStatus.Pending && DonorDeletedAtUtc.HasValue;

    // المتبرع اختار يخفي هويته: الاسم بيتحجب عن الناس، والمبلغ بيفضل ظاهر،
    // والحكيم وصاحب التبرع بيشوفوا الاسم الحقيقي.
    public bool IsAnonymous { get; private set; }

    // غرض التبرع المالي: زكاة مال / زكاة فطر / صدقة / تشغيل المنصة.
    // الافتراضي صدقة، والغرض هو اللي بيحدد الخزنة (WalletRouting).
    public DonationPurpose DonationPurpose { get; private set; } = DonationPurpose.Sadaqa;

    // قناة الدفع اللي المتبرع اختارها قبل التحويل (إنستاباي / فودافون كاش...):
    // إجبارية في كل تبرع مالي جديد، ولقطتها كاملة وقت التبرع (النوع والرقم/
    // اليوزرنيم واسم المستلم وكلمة الملاحظة)، فلو الطريقة اتعدلت أو اتوقفت
    // بعدين، الحكيم لسه شايف القناة اللي التحويل اتعمل عليها فعلاً.
    // null في الحقول دي = تبرع قديم اتعمل قبل إلزام القناة.
    public Guid? TransferMethodId { get; private set; }
    public string? TransferMethodKind { get; private set; }
    public string? TransferMethodNumber { get; private set; }
    public string? TransferMethodRecipientName { get; private set; }
    public string? TransferMethodNoteInstruction { get; private set; }
    public string? TransferMethodPaymentLink { get; private set; }

    // تسجيل قناة الدفع المختارة على التبرع. القناة لازم تكون موجودة ومفعّلة
    // وقت التبرع؛ التحقق من وجودها مسؤولية الـhandler، وهنا بنحفظ الـsnapshot.
    public void RecordTransferMethod(TransferMethod method)
    {
        if (method is null || method.Id == Guid.Empty || !method.IsEnabled)
            throw new DomainException("قناة الدفع المختارة مش متاحة. اختار قناة تانية وحاول تاني.");

        TransferMethodId = method.Id;
        TransferMethodKind = method.Kind;
        TransferMethodNumber = method.Number;
        TransferMethodRecipientName = method.RecipientName;
        TransferMethodNoteInstruction = method.NoteInstruction;
        TransferMethodPaymentLink = method.PaymentLink;
    }

    // نفس الـsnapshot من حجز مبلغ سابق: القناة كانت مفعّلة وقت الحجز،
    // ولو اتوقفت بعده التحويل حصل عليها فعلاً، فبتتسجل زي ما هي.
    public void RecordTransferMethodSnapshot(Guid transferMethodId, string? transferMethodKind)
    {
        if (transferMethodId == Guid.Empty)
            throw new DomainException("قناة الدفع المختارة مش متاحة. اختار قناة تانية وحاول تاني.");

        TransferMethodId = transferMethodId;
        TransferMethodKind = transferMethodKind;
    }

    // فائض: المتبرع حوّل فعلاً ورفع إيصال، بس المبلغ ما عادش متاح على
    // الحالة اللي قصدها (اكتملت، أو حجزه انتهى وغيره خد المبلغ، أو
    // حوّل أكتر من المتبقي). الطلب والإيصال بيتحفظوا مستنيين قرار
    // الحكيم بدل ما يترفضوا ويضيع الإيصال. CaseId بيبقى null عشان
    // الفائض ما يدخلش في متبقي/متعهد الحالة ولا يكملها، والحالة
    // المقصودة بتتسجل هنا للمراجعة بس (من غير FK: حذف الحالة ما
    // يمسحش سجل فلوس لسه مستني قرار).
    public bool IsSurplus { get; private set; }
    public Guid? SurplusIntendedCaseId { get; private set; }

    // سبب الفائض بكود ثابت: CASE_COMPLETED / CASE_NOT_OPEN /
    // AMOUNT_EXCEEDS_AVAILABLE / TURN_EXPIRED / NOT_YOUR_TURN
    public string? SurplusReason { get; private set; }

    // مصير الفائض: مستني قرار، اتحوّل لحالة تانية بموافقة المتبرع،
    // اتطلب استرداده، اتسترد بره التطبيق، أو الحكيم قبله/رفضه.
    // IsSurplus بيفضل علم تاريخي حتى بعد الحسم، ودي اللي بتقول
    // لسه مستني قرار ولا اتحسم وإزاي.
    public SurplusResolutionStatus SurplusResolution { get; private set; }
        = SurplusResolutionStatus.None;
    public Guid? SurplusRedirectedToCaseId { get; private set; }
    public DateTime? SurplusRefundRequestedAtUtc { get; private set; }
    public DateTime? SurplusResolvedAtUtc { get; private set; }

    // فائض لسه مستني قرار فعلياً (قرار المتبرع أو متابعة الحكيم
    // لطلب الاسترداد)، ولسه ما اتحسمش بأي شكل.
    public bool IsSurplusAwaitingDecision =>
        IsSurplus && Status == DonationStatus.Pending
        && SurplusResolution is SurplusResolutionStatus.PendingDecision
            or SurplusResolutionStatus.RefundRequested;

    public void MarkAsSurplus(Guid intendedCaseId, string reason)
    {
        if (Type != DonationType.Financial || Status != DonationStatus.Pending)
            throw new DomainException("الفائض بيتسجل على تبرع مالي لسه مستني المراجعة بس.");
        if (intendedCaseId == Guid.Empty)
            throw new DomainException("الحالة المقصودة مطلوبة لتسجيل الفائض.");

        IsSurplus = true;
        SurplusIntendedCaseId = intendedCaseId;
        SurplusReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        SurplusResolution = SurplusResolutionStatus.PendingDecision;
        CaseId = null;
        // فلوس اتحوّلت فعلاً ومستنية قرار الحكيم، مش تعهد بمهلة:
        // مفيش انتهاء تلقائي يرفضها ويضيّع حق المتبرع.
        ConfirmDeadline = null;
    }

    // تحويل الفائض لحالة تانية بموافقة المتبرع: نفس التبرع ونفس
    // الإيصال وكود الدفع بيتنقلوا للحالة الجديدة كتعهد معلّق مستني
    // تأكيد الحكيم، من غير تبرع جديد ولا دفع تاني. مرة واحدة بس:
    // بعد الحسم بأي شكل مفيش تحويل تاني. فحص متبقي الحالة الجديدة
    // وطابورها مسؤولية الـhandler تحت قفل صف الحالة.
    public void RedirectSurplusToCase(Guid targetCaseId, DateTime nowUtc)
    {
        EnsureSurplusAwaitingDecision();
        if (targetCaseId == Guid.Empty)
            throw new DomainException("الحالة اللي هيتحوّل لها الفائض مطلوبة.");

        CaseId = targetCaseId;
        SurplusRedirectedToCaseId = targetCaseId;
        SurplusResolution = SurplusResolutionStatus.Redirected;
        SurplusResolvedAtUtc = nowUtc;
        // الفلوس اتحوّلت فعلاً من قبل: مفيش مهلة تأكيد تنتهي
        // وترفضها، القرار للحكيم بس زي ما كان وهي فائض.
        ConfirmDeadline = null;
    }

    // طلب استرداد الفائض: بيتسجل كحالة قابلة للمتابعة عند الحكيم
    // بكود الدفع، والاسترداد نفسه بيحصل بره التطبيق (مفيش دفع
    // إلكتروني). تكرار الطلب ما بيغيّرش حاجة ويرجع false.
    public bool RequestSurplusRefund(DateTime nowUtc)
    {
        EnsureSurplusAwaitingDecision();
        if (SurplusResolution == SurplusResolutionStatus.RefundRequested)
            return false;

        SurplusResolution = SurplusResolutionStatus.RefundRequested;
        SurplusRefundRequestedAtUtc = nowUtc;
        return true;
    }

    // الحكيم أكّد إن مبلغ الفائض رجع للمتبرع بره التطبيق: السجل
    // بيقفل Cancelled (مش رفض إيصال) وبيخرج من طابور المراجعة،
    // وكود الدفع والإيصال بيفضلوا للمراجعة والمطابقة.
    public void MarkSurplusRefunded(DateTime nowUtc)
    {
        EnsureSurplusAwaitingDecision();
        SurplusResolution = SurplusResolutionStatus.Refunded;
        SurplusResolvedAtUtc = nowUtc;
        Status = DonationStatus.Cancelled;
        RejectionReason = "تم استرداد مبلغ الفائض للمتبرع خارج التطبيق.";
    }

    // حسم الحكيم المباشر للفائض من طابور المراجعة: الاعتماد
    // (verify) = قبوله كتبرع عام، والرفض = رفض الإيصال/الطلب.
    // بيتسجل المصير عشان ما يفضلش «مستني قرار» بعد ما اتحسم.
    public void ResolveSurplusByHakim(bool accepted, DateTime nowUtc)
    {
        if (!IsSurplusAwaitingDecision)
            return;
        SurplusResolution = accepted
            ? SurplusResolutionStatus.AcceptedByHakim
            : SurplusResolutionStatus.RejectedByHakim;
        SurplusResolvedAtUtc = nowUtc;
    }

    private void EnsureSurplusAwaitingDecision()
    {
        if (!IsSurplus)
            throw new DomainException("التبرع ده مش فائض.");
        if (!IsSurplusAwaitingDecision)
            throw new DomainException("الفائض ده اتحسم خلاص، وماينفعش يتحسم تاني.");
    }

    private Donation() { }
    // التبرع المالي: نفس تعيينات CreateFinancial بالظبط، من غير فحوصات (الفحص مسؤولية الـ factory)
    public Donation(Guid donorId, decimal amount, string? proofPictureUrl, Guid? caseId = null, Guid? walletId = null, bool isAnonymous = false,
        DonationPurpose purpose = DonationPurpose.Sadaqa, string? referenceCode = null)
    {
        Id = Guid.NewGuid();
        // كل تبرع بياخد كود مرجعي، حتى المسجل. اللي بيولّده بيتأكد من فرادته
        // الأول (DonationReferenceCodeFactory)، ولو مفيش بنولّد هنا كخط أخير.
        ReferenceCode = GuestReferenceCode.Normalize(referenceCode ?? GuestReferenceCode.Generate());
        DonorId = donorId;
        Type = DonationType.Financial;
        Status = DonationStatus.Pending;
        Amount = amount;
        CaseId = caseId;
        WalletId = walletId;
        ProofPictureUrl = proofPictureUrl;
        IsAnonymous = isAnonymous;
        DonationPurpose = purpose;
        CreatedAt = DateTime.UtcNow;
        EnsureDonorIdentity();
    }

    // Financial Donation Factory
    public static Donation CreateFinancial(Guid donorId, decimal amount, string? proofPictureUrl, Guid? caseId = null, Guid? walletId = null, bool isAnonymous = false,
        DonationPurpose purpose = DonationPurpose.Sadaqa, string? referenceCode = null)
    {
        if (amount <= 0) throw new DomainException("Donation amount must be positive.");
        if (caseId == null && walletId == null) throw new DomainException("Financial donation must target a case or a wallet.");

        var donation = new Donation
        {
            Id = Guid.NewGuid(),
            DonorId = donorId,
            ReferenceCode = GuestReferenceCode.Normalize(referenceCode ?? GuestReferenceCode.Generate()),
            Type = DonationType.Financial,
            Status = DonationStatus.Pending,
            Amount = amount,
            CaseId = caseId,
            WalletId = walletId,
            ProofPictureUrl = proofPictureUrl,
            IsAnonymous = isAnonymous,
            DonationPurpose = purpose,
            CreatedAt = DateTime.UtcNow
        };

        donation.EnsureDonorIdentity();

        return donation;
    }

    // تبرع ضيف: نفس مسار التبرع المالي (Pending لحد ما الحكيم يأكد التحويل)،
    // بس من غير أي حساب ومن غير أي بيانات شخصية. اللي بيعرّفه هو الكود
    // المرجعي القصير اللي بيتقال للضيف وبيظهر للحكيم في طابور المراجعة.
    // الحالة اختيارية: من غير حالة التبرع بيبقى تبرع عام للصندوق العام،
    // ونفس القواعد بالظبط (كود مرجعي، إيصال اختياري، مراجعة الحكيم).
    public static Donation CreateGuest(
        decimal amount,
        Guid? caseId,
        string referenceCode,
        string? guestFingerprint = null,
        DonationPurpose purpose = DonationPurpose.Sadaqa,
        string? guestDeviceHash = null)
    {
        if (amount <= 0) throw new DomainException("مبلغ التبرع لازم يكون أكبر من صفر.");
        if (caseId == Guid.Empty) throw new DomainException("معرّف الحالة اللي جاي مش صالح. سيب الحالة فاضية لو التبرع عام.");
        if (!GuestReferenceCode.IsValid(referenceCode))
            throw new DomainException("الكود المرجعي لازم يكون من ٦ لـ ٨ حروف من غير 0 و1 وO وI.");

        var donation = new Donation
        {
            Id = Guid.NewGuid(),
            DonorId = null,
            IsGuestDonation = true,
            ReferenceCode = GuestReferenceCode.Normalize(referenceCode),
            GuestFingerprint = guestFingerprint,
            GuestDeviceHash = guestDeviceHash,
            Type = DonationType.Financial,
            Status = DonationStatus.Pending,
            Amount = amount,
            CaseId = caseId,
            // تبرع الضيف من غير صورة إثبات ومن غير أي بيانات شخصية
            IsAnonymous = true,
            DonationPurpose = purpose,
            CreatedAt = DateTime.UtcNow
        };

        donation.EnsureDonorIdentity();

        return donation;
    }

    // قاعدة الهوية: كل تبرع إما لحساب مسجل أو تبرع ضيف، واحد بس من الاتنين.
    // تبرع الضيف لازم يكون معاه كود مرجعي، والمسجل لازم يكون معاه DonorId.
    private void EnsureDonorIdentity()
    {
        var hasUser = DonorId.HasValue && DonorId.Value != Guid.Empty;

        if (IsGuestDonation)
        {
            if (hasUser)
                throw new DomainException("تبرع الضيف مينفعش يتربط بحساب.");

            if (!GuestReferenceCode.IsValid(ReferenceCode))
                throw new DomainException("تبرع الضيف لازم يكون معاه كود مرجعي من ٤ لـ ٦ أرقام.");

            return;
        }

        if (!hasUser)
            throw new DomainException("التبرع لازم يكون لحساب مسجل أو تبرع ضيف بكود مرجعي.");
    }

    // الخزنة اللي الفلوس لازم تتحط فيها: بتتحسب من الغرض ووجود الحالة،
    // ومش بتتقري من العميل ولا من walletId المحفوظ.
    public WalletCategory RequiredWallet() =>
        WalletRouting.For(DonationPurpose, CaseId.HasValue);

    // In-Kind Donation Factory
    public static Donation CreateInKind(Guid donorId, Guid caseItemId, string? referenceCode = null)
    {
        var donation = new Donation
        {
            Id = Guid.NewGuid(),
            DonorId = donorId,
            ReferenceCode = GuestReferenceCode.Normalize(referenceCode ?? GuestReferenceCode.Generate()),
            Type = DonationType.InKind,
            Status = DonationStatus.Pending,
            CaseItemId = caseItemId,
            CreatedAt = DateTime.UtcNow
        };

        donation.EnsureDonorIdentity();

        return donation;
    }

    // المتبرع يقدر يرفع إيصال أول مرة، أو يستبدله بس لو الطلب معلّق
    // من الحكيم لنقص في المرفقات. طول ما الحكيم بيراجع عادي، الإيصال
    // المرفوع ما يتغيرش (قرار محمود 29 ديسمبر).
    public bool CanChangeReceipt =>
        Type == DonationType.Financial && Status == DonationStatus.Pending
        && (string.IsNullOrWhiteSpace(ReceiptUrl) || IsSuspended);

    // فحص إن المتبرع يقدر يرفع إيصال دلوقتي. بيتنادى قبل حفظ الملف عشان مايتسابش
    // ملف يتيم على السيرفر لو الطلب مرفوض.
    public void EnsureCanSetReceipt(Guid donorId)
    {
        if (DonorId != donorId) throw new DomainException("التبرع ده مش بتاعك.");

        EnsureReceiptWindow();
    }

    // إيصال تبرع الضيف: مفيش صاحب حساب، فالإيصال بيتربط بالتبرع نفسه.
    // نفس شروط إيصال المسجل: تبرع مالي لسه مستني مراجعة الحكيم.
    public void EnsureCanSetGuestReceipt()
    {
        if (!IsGuestDonation) throw new DomainException("التبرع ده مش تبرع ضيف.");

        EnsureReceiptWindow();
    }

    public void SetGuestReceipt(string receiptUrl, string? receiptContentType, DateTime uploadedAtUtc)
    {
        EnsureCanSetGuestReceipt();

        ReceiptUrl = receiptUrl;
        ReceiptContentType = receiptContentType;
        ReceiptUploadedAt = uploadedAtUtc;
        CompleteAttachments(uploadedAtUtc);
    }

    private void EnsureReceiptWindow()
    {
        if (Type != DonationType.Financial) throw new DomainException("الإيصال بيتضاف للتبرعات المالية بس.");
        if (Status != DonationStatus.Pending) throw new DomainException("الإيصال مبيتغيرش بعد ما التبرع يتراجع.");
        // استبدال إيصال موجود للمعلّق بس: الحكيم بيراجع اللي اترفع،
        // والمتبرع ما يبدّلوش من وراه إلا لو الحكيم علّق الطلب وطلب مرفق.
        if (!string.IsNullOrWhiteSpace(ReceiptUrl) && !IsSuspended)
            throw new DomainException("الإيصال مرفوع والحكيم بيراجعه، ومش بيتبدّل إلا لو الحكيم علّق الطلب وطلب مرفق ناقص.");
    }

    // المتبرع يقدر يرفع إيصال بالكود المرجعي: نفس شرط المسجل (مالي ولسه مستني
    // المراجعة)، وكمان مايكونش فيه إيصال مرفوع قبل كده. الرفع بالكود
    // مابيستبدلش، فإيصال واحد بس لكل تبرع من المسار ده.
    public bool CanAttachReceiptByCode =>
        CanChangeReceipt
        && (string.IsNullOrWhiteSpace(ReceiptUrl) || IsSuspended);

    // الرفع بالكود: مفيش صاحب حساب نتأكد منه، فالكود هو المفتاح. نفس شروط
    // نافذة الإيصال، وبيرفض لو فيه إيصال موجود بدل ما يستبدله.
    public void EnsureCanSetReceiptByCode()
    {
        EnsureReceiptWindow();

        // الرفع بالكود ما بيستبدلش إيصال موجود، إلا لو العملية
        // معلّقة من الحكيم والمطلوب مرفق جديد يكمل الناقص
        if (!string.IsNullOrWhiteSpace(ReceiptUrl) && !IsSuspended)
            throw new DomainException("الإيصال مرفوع بالفعل للتبرع ده.");
    }

    public void SetReceiptByCode(string receiptUrl, string? receiptContentType, DateTime uploadedAtUtc)
    {
        EnsureCanSetReceiptByCode();

        if (string.IsNullOrWhiteSpace(receiptUrl)) throw new DomainException("ملف الإيصال مطلوب.");

        ReceiptUrl = receiptUrl;
        ReceiptContentType = receiptContentType;
        ReceiptUploadedAt = uploadedAtUtc;
        CompleteAttachments(uploadedAtUtc);
    }

    // رفع الإيصال أول مرة، أو استبداله أثناء التعليق بس
    public void SetReceipt(Guid donorId, string receiptUrl, string? receiptContentType, DateTime uploadedAtUtc)
    {
        EnsureCanSetReceipt(donorId);

        if (string.IsNullOrWhiteSpace(receiptUrl)) throw new DomainException("ملف الإيصال مطلوب.");

        ReceiptUrl = receiptUrl;
        ReceiptContentType = receiptContentType;
        ReceiptUploadedAt = uploadedAtUtc;
        CompleteAttachments(uploadedAtUtc);
    }

    // بدء مهلة تأكيد التعهد (بتتنادى وقت إنشاء التعهد)
    public void StartConfirmationWindow(DateTime? fromUtc = null)
    {
        ConfirmDeadline = (fromUtc ?? DateTime.UtcNow).AddHours(ConfirmationWindowHours);
    }

    // الساعات الباقية للتأكيد (بتقرّب لفوق، وصفر لو الوقت خلص)
    public int HoursLeftToConfirm(DateTime nowUtc)
    {
        if (!ConfirmDeadline.HasValue) return 0;

        var left = (int)Math.Ceiling((ConfirmDeadline.Value - nowUtc).TotalHours);
        return left < 0 ? 0 : left;
    }

    // المهلة خلصت والتحويل لسه ماتأكدش
    public bool IsExpired(DateTime nowUtc) =>
        ConfirmDeadline.HasValue && nowUtc >= ConfirmDeadline.Value;

    // تعليم إن التذكير اتبعت (isFinal = التذكير الأخير قبل الإيصال)
    public void MarkReminderSent(bool isFinal)
    {
        if (isFinal)
            FinalReminderSentAt = DateTime.UtcNow;
        else
            ReminderSentAt = DateTime.UtcNow;
    }

    public void MarkHakimReminderSent(DateTime nowUtc) =>
        HakimReminderSentAt = nowUtc;

    public void MarkCompletionReminderSent(DateTime nowUtc) =>
        CompletionReminderSentAtUtc = nowUtc;

    public void MarkSuspensionReturned(DateTime nowUtc) =>
        SuspensionReturnedAtUtc = nowUtc;

    // آخر ٦ ساعات في المهلة القديمة: التذكير الأخير قبل الإيصال
    public const int FinalReminderWindowHours = 6;

    // اللي الجوب المفروض يعمله لطلب الدفع ده دلوقتي. مفيش انتهاء
    // تلقائي أبدًا (قرار 9): قبل الإيصال التذكير للمتبرع، وبعد
    // الإيصال للحكيم بس (قرارا 3 و4)، والمعلّقة ليها تذكير إكمال
    // وبعد مهلتها بترجع للحكيم من غير رفض تلقائي.
    public DonationReminderAction NextReminderAction(DateTime nowUtc)
    {
        // الفائض مستني اختيار المتبرع/قرار الحكيم: مفيش تذكير
        // مهلة ولا انتهاء، زي ما كان
        if (IsSurplus)
            return DonationReminderAction.None;

        if (Status != DonationStatus.Pending)
            return DonationReminderAction.None;

        if (IsSuspended)
        {
            if (IsSuspensionOverdue(nowUtc))
                return SuspensionReturnedAtUtc.HasValue
                    ? DonationReminderAction.None
                    : DonationReminderAction.ReturnToHakim;

            // تذكير واحد قبل مهلة الإكمال بيوم
            if (CompletionDeadlineUtc.HasValue
                && nowUtc >= CompletionDeadlineUtc.Value.AddHours(-24)
                && !CompletionReminderSentAtUtc.HasValue)
                return DonationReminderAction.CompletionReminder;

            return DonationReminderAction.None;
        }

        var hasReceipt = !string.IsNullOrWhiteSpace(ReceiptUrl);

        if (hasReceipt)
        {
            // القرار عند الحكيم: تذكير ليه هو بس بعد 48 ساعة من
            // الطلب، ولا تذكير للمتبرع عن فعل مش بإيده
            return nowUtc >= CreatedAt.AddHours(FirstReminderAfterHours)
                   && !HakimReminderSentAt.HasValue
                ? DonationReminderAction.HakimReminder
                : DonationReminderAction.None;
        }

        // طلب قديم من غير إيصال: التذكير للمتبرع زي ما كان، بس
        // من غير تحرير تلقائي لما المهلة تخلص
        if (!ConfirmDeadline.HasValue)
            return DonationReminderAction.None;

        if (nowUtc >= ConfirmDeadline.Value)
        {
            // المهلة عدت ولسه مفيش إيصال: الحسم للحكيم، وتذكيره
            // مرة واحدة بدل الرفض التلقائي
            return HakimReminderSentAt.HasValue
                ? DonationReminderAction.None
                : DonationReminderAction.HakimReminder;
        }

        var hoursLeft = HoursLeftToConfirm(nowUtc);

        if (hoursLeft <= FinalReminderWindowHours && !FinalReminderSentAt.HasValue)
            return DonationReminderAction.FinalReminder;

        if (hoursLeft <= ConfirmationWindowHours - FirstReminderAfterHours && !ReminderSentAt.HasValue)
            return DonationReminderAction.FirstReminder;

        return DonationReminderAction.None;
    }

    // تعليق عملية الدفع من الحكيم لنقص مرفقات: سبب/ناقص مكتوب
    // إلزامي، ومهلة إكمال 72 ساعة من لحظة التعليق. الحالة بتفضل
    // Pending فالمبلغ يفضل محجوز طول التعليق.
    public void Suspend(string? reason, DateTime nowUtc)
    {
        if (Status != DonationStatus.Pending)
            throw new DomainException("التعليق لطلبات الدفع اللي لسه مستنية قرار الحكيم بس.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("سبب تعليق عملية الدفع والناقص المطلوب لازم يتكتبوا.");

        SuspensionReason = reason.Trim();
        SuspendedAtUtc = nowUtc;
        CompletionDeadlineUtc = nowUtc.AddHours(CompletionWindowHours);
        CompletionReminderSentAtUtc = null;
        SuspensionReturnedAtUtc = null;
        AttachmentsCompletedAtUtc = null;
    }

    // إكمال المرفقات برفع جديد: التعليق بيخلص والطلب بيرجع
    // للحكيم يؤكد أو يرفض. السبب بيفضل باين للحكيم يقارن بيه.
    public bool CompleteAttachments(DateTime nowUtc)
    {
        if (!IsSuspended)
            return false;

        AttachmentsCompletedAtUtc = nowUtc;
        CompletionDeadlineUtc = null;
        SuspensionReturnedAtUtc = null;
        // تذكير حكيم جديد بعد الإكمال لو اتأخر القرار
        HakimReminderSentAt = null;
        return true;
    }

    // تمديد الحكيم (قرار 7): ثابت +72 ساعة من لحظة التمديد،
    // تصفير أعلام التذكير، من غير باراميتر ساعات حر. للمعلّقة
    // بيمدد مهلة الإكمال، ولطلب قديم بمهلة بيمدد مهلته.
    public void Extend(DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;

        if (IsSurplus)
            throw new DomainException("الفائض مستني قرار الحكيم، ومالوش مهلة تتمدد.");
        if (Status != DonationStatus.Pending)
            throw new DomainException("التمديد لطلبات الدفع اللي لسه مستنية قرار الحكيم بس.");

        if (IsSuspended)
        {
            CompletionDeadlineUtc = now.AddHours(ExtensionHours);
            CompletionReminderSentAtUtc = null;
            SuspensionReturnedAtUtc = null;
            ExtendedAt = now;
            return;
        }

        if (!ConfirmDeadline.HasValue)
            throw new DomainException("طلب الدفع ده مفيهوش مهلة أصلاً تتمدد.");

        ConfirmDeadline = now.AddHours(ExtensionHours);
        ReminderSentAt = null;
        FinalReminderSentAt = null;
        HakimReminderSentAt = null;
        ExtendedAt = now;
    }

    public void Verify()
    {
        if (Status != DonationStatus.Pending) throw new DomainException("Only pending donations can be verified.");
        Status = DonationStatus.Verified;
    }

    public void MarkAsDelivered()
    {
        if (Status != DonationStatus.Verified) throw new DomainException("Only verified donations can be marked as delivered.");
        Status = DonationStatus.Delivered;
    }

    // حذف حساب المتبرع: السجل المالي بيفضل (المبلغ والغرض والحالة وكود
    // التتبع وقناة الدفع) كهوية مجهولة، والإيصال وصورة الإثبات ملفات
    // شخصية بتتمسح ومراجعها بتتشال هنا. بيرجع مسارات الملفات اللي لازم
    // تتحذف من التخزين بعد نجاح الحفظ.
    public IReadOnlyList<string> AnonymizeDonor(DateTime? deletedAtUtc = null)
    {
        var files = new[] { ProofPictureUrl, ReceiptUrl }
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Select(f => f!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        IsAnonymous = true;
        if (Status == DonationStatus.Pending)
            DonorDeletedAtUtc = deletedAtUtc ?? DateTime.UtcNow;
        SuspensionReason = null;
        ProofPictureUrl = null;
        ReceiptUrl = null;
        ReceiptContentType = null;
        ReceiptUploadedAt = null;
        IdempotencyKey = null;
        GuestFingerprint = null;
        GuestDeviceHash = null;

        return files;
    }

    // رفض الحكيم نهائي (قرار 10): سبب مكتوب إلزامي، ومفيش إعادة
    // رفع على نفس الطلب بعد الرفض. القابل للإصلاح بيروح للتعليق
    // مش للرفض.
    public void Reject(string? reason = null)
    {
        if (Status != DonationStatus.Pending) throw new DomainException("Only pending donations can be rejected.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("سبب رفض طلب الدفع لازم يتكتب.");
        Status = DonationStatus.Rejected;
        RejectionReason = reason.Trim();
    }
}
