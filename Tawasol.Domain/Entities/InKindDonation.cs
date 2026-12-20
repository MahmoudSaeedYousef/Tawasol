using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Domain.Entities;

public class InKindDonation
{
    public Guid Id { get; private set; }

    // الكود المرجعي القصير للتعهد العيني: المتعهد بياخده بعد التعهد وبيرجع بيه
    // للمنصة يتابع تعهده وصل لفين — نفس كود التبرع المالي بالظبط، ونفس الأبجدية.
    // الصفوف القديمة اتولدت لها أكواد في الـmigration.
    public string? ReferenceCode { get; private set; }
    public string? IdempotencyKey { get; private set; }

    public void SetIdempotencyKey(string? key) => IdempotencyKey = key;
    public Guid DonorId { get; private set; }
    public Guid CaseItemId { get; private set; }
    public ItemCondition ItemCondition { get; private set; }
    public int Quantity { get; set; } = 0;
    public DonationStatus Status { get; set; }
    public string? EvidencePhotoUrl { get; private set; }
    public string? DeliveryPhotoUrl { get; private set; }

    // سبب قرار الحكيم: اختياري وقت رفض المعلّق، وإلزامي وقت إلغاء
    // المقبول (CancelByHakim). نفس العمود للحالتين عشان السبب يوصل
    // للمتعهد في نفس الحقل اللي الواجهات بتقراه أصلًا، من غير migration.
    public string? RejectionReason { get; private set; }

    // آخر وقت لرفع صورة الإثبات، بيتحدد وقت قبول التعهد
    public DateTime? ProofDeadline { get; private set; }

    // صورة الإثبات اللي رفعها المتعهد بعد القبول
    public string? ProofPhotoUrl { get; private set; }

    // وقت ما المتعهد رفع صورة الإثبات (null = لسه مرفعش)
    public DateTime? ProofSubmittedAt { get; private set; }
    public bool LocationVerificationSkipped { get; private set; }
    public DateTime CreatedAt { get; private set; }

    // مهمل: كان إلغاء التعهد المعلّق تلقائيًا بعد 48 ساعة واتلغى
    // بقرار محمود 9 (2026-12-19): مفيش تبرع بينتهي تلقائيًا،
    // والتعهد المعلّق مستني قرار الحكيم من غير مهلة على المتعهد.
    public const int ConfirmationWindowHours = 48;

    // مدة إثبات التعهد بعد القبول: المتعهد عنده 48 ساعة يرفع صورة
    // الإثبات، بتذكير واحد قبل ما تخلص والإثبات المتأخر بيتقبل
    // (قرار 8). مفيش إلغاء تلقائي بسببها.
    public const int ProofWindowHours = 48;

    // آخر وقت لازم يتأكد فيه التعهد = وقت الإنشاء + 48 ساعة
    public DateTime ConfirmationDeadline => CreatedAt.AddHours(ConfirmationWindowHours);

    // الساعات الباقية للتأكيد (بتقرّب لفوق، وصفر لو الوقت خلص)
    public int HoursLeftToConfirm(DateTime nowUtc)
    {
        var left = (int)Math.Ceiling((ConfirmationDeadline - nowUtc).TotalHours);
        return left < 0 ? 0 : left;
    }

    // التعهد المعلّق مستني قرار الحكيم ومفيش مهلة على المتعهد،
    // فمفيش ميعاد انتهاء بيتعرض له (قرار 9)
    public DateTime? PendingConfirmationDeadline => null;

    public int? PendingHoursLeftToConfirm(DateTime nowUtc) => null;

    // المتعهد لسه مطلوب منه يرفع صورة الإثبات: التعهد مقبول ومفيش صورة
    public bool RequiresProof =>
        Status == DonationStatus.Verified && !ProofSubmittedAt.HasValue;

    // المتعهد رفع صورة الإثبات
    public bool ProofSubmitted => ProofSubmittedAt.HasValue;

    // سبب قرار الحكيم اللي بيتعرض للمتعهد: بيظهر لو التعهد مرفوض، أو
    // ملغي بقرار الحكيم (إلغاء المتعهد نفسه مالوش سبب، فبيرجع null)
    public string? RejectionReasonForDonor =>
        Status is DonationStatus.Rejected or DonationStatus.Cancelled
            ? RejectionReason
            : null;

    // وقت ما اتبعت تذكير الـ 24 ساعة، ووقت ما اتبعت التذكير الأخير قبل الإلغاء.
    // موجودين عشان كل تذكير يتبعت مرة واحدة بس مش مع كل تشغيل للجوب.
    public DateTime? ReminderSentAt { get; private set; }
    public DateTime? FinalReminderSentAt { get; private set; }

    // تذكير إثبات التعهد بعد القبول اتبعت إمتى (مرة واحدة قبل
    // مهلة الـ48 ساعة، قرار 8)
    public DateTime? ProofReminderSentAtUtc { get; private set; }

    // المتعهد اختار يخفي هويته: الاسم بيتحجب عن الناس، والكمية بتفضل ظاهرة،
    // والحكيم وصاحب التعهد بيشوفوا الاسم الحقيقي.
    public bool IsAnonymous { get; private set; }

    private InKindDonation() { }

    public InKindDonation(Guid donorId, Guid caseItemId, ItemCondition itemCondition,int quantity, string? evidencePhotoUrl = null, bool isAnonymous = false,
        string? referenceCode = null)
    {
        Id = Guid.NewGuid();
        // كل تعهد عيني بياخد كود مرجعي زي التبرع المالي. اللي بيولّده بيتأكد
        // من فرادته الأول (في الجدولين)، ولو مفيش بنولّد هنا كخط أخير.
        ReferenceCode = GuestReferenceCode.Normalize(referenceCode ?? GuestReferenceCode.Generate());
        DonorId = donorId;
        CaseItemId = caseItemId;
        ItemCondition = itemCondition;
        Quantity = quantity;
        EvidencePhotoUrl = evidencePhotoUrl;
        IsAnonymous = isAnonymous;
        Status = DonationStatus.Pending;
        CreatedAt = DateTime.UtcNow;
    }

    public void Verify()
    {
        if (Status != DonationStatus.Pending) throw new DomainException("Only pending donations can be verified.");
        Status = DonationStatus.Verified;

        // ميعاد إثبات التعهد بيبدأ من لحظة القبول
        ProofDeadline = DateTime.UtcNow.AddHours(ProofWindowHours);
        ProofReminderSentAtUtc = null;
    }

    // فحص إن المتعهد يقدر يرفع إثبات دلوقتي. بيتنادى قبل حفظ الملف عشان مايتسابش
    // ملف يتيم على السيرفر لو الطلب مرفوض.
    public void EnsureCanSubmitProof(Guid donorId)
    {
        if (DonorId != donorId) throw new DomainException("التعهد ده مش بتاعك.");
        if (Status != DonationStatus.Verified) throw new DomainException("مينفعش ترفع إثبات لتعهد مش مقبول.");
        if (ProofSubmittedAt.HasValue) throw new DomainException("الإثبات مرفوع بالفعل على التعهد ده.");
    }

    // رفع صورة إثبات التعهد بعد القبول. القواعد هنا في الدومين عشان تتنفذ في
    // أي مسار وتتختبر من غير داتابيز.
    public void SubmitProof(Guid donorId, string proofPhotoUrl, DateTime submittedAtUtc)
    {
        EnsureCanSubmitProof(donorId);

        if (string.IsNullOrWhiteSpace(proofPhotoUrl)) throw new DomainException("صورة الإثبات مطلوبة.");

        // الصورة المتأخرة بتتقبل وبتتسجل بوقتها الفعلي، عشان التعهد مايفضلش
        // معلق من غير إثبات ومفيش طريقة لصاحبه يصلّح. التأخير بيبان من الفرق
        // بين ProofSubmittedAt وProofDeadline.
        ProofPhotoUrl = proofPhotoUrl;
        ProofSubmittedAt = submittedAtUtc;
    }

    public void MarkAsDelivered(string deliveryPhotoUrl, bool locationVerificationSkipped = false)
    {
        // التسليم للمقبول بس: المعلّق ما بيُسلَّمش ولا بيُقبل ضمنيًا
        if (Status != DonationStatus.Verified) throw new DomainException("Donation must be verified to be marked as delivered.");
        if (string.IsNullOrWhiteSpace(deliveryPhotoUrl)) throw new DomainException("A delivery photo is required to mark as delivered.");
        
        DeliveryPhotoUrl = deliveryPhotoUrl;
        LocationVerificationSkipped = locationVerificationSkipped;
        Status = DonationStatus.Delivered;
    }

    // تذكير الإثبات مستحق؟ مقبول ولسه ما رفعش، ومهلة الـ48 ساعة
    // قربت تخلص (آخر 12 ساعة) والتذكير ما اتبعتش قبل كده
    public bool IsProofReminderDue(DateTime nowUtc) =>
        RequiresProof
        && ProofDeadline.HasValue
        && !ProofReminderSentAtUtc.HasValue
        && nowUtc >= ProofDeadline.Value.AddHours(-12)
        && nowUtc < ProofDeadline.Value;

    public void MarkProofReminderSent(DateTime nowUtc) =>
        ProofReminderSentAtUtc = nowUtc;

    // تعليم إن التذكير اتبعت (علامات قديمة لتعهدات معلّقة)
    public void MarkReminderSent(bool isFinal)
    {
        if (isFinal)
            FinalReminderSentAt = DateTime.UtcNow;
        else
            ReminderSentAt = DateTime.UtcNow;
    }

    // حذف حساب المتعهد: التعهد بيفضل بسجل مجهول (البند والكمية والحالة
    // وكود التتبع)، وصور الإثبات اللي رفعها المتعهد بتتمسح. صورة
    // التسليم بتفضل لأنها إثبات تسليم الحالة من اللجنة، مش ملف شخصي
    // للمتعهد. بيرجع مسارات الملفات اللي لازم تتحذف من التخزين.
    public IReadOnlyList<string> AnonymizeDonor()
    {
        var files = new[] { EvidencePhotoUrl, ProofPhotoUrl }
            .Where(f => !string.IsNullOrWhiteSpace(f))
            .Select(f => f!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        IsAnonymous = true;
        EvidencePhotoUrl = null;
        ProofPhotoUrl = null;
        IdempotencyKey = null;

        return files;
    }

    public void Reject(string? reason = null)
    {
        if (Status != DonationStatus.Pending) throw new DomainException("Only pending donations can be rejected.");
        Status = DonationStatus.Rejected;

        // السبب اختياري: بنشيل المسافات الزايدة، والفاضي بيتخزن null
        RejectionReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }

    // إلغاء الحكيم لتعهد مقبول (Verified) بسبب مكتوب إلزامي: الكمية
    // المحجوزة بتتحرر في البند من الهاندلر (RevertPledge على Quantity،
    // وهي الكمية غير المسلّمة بس — التسليم الجزئي بيصغّرها، فالجزء
    // المسلّم ما بيتلغيش ولا بيتحرر). المعلّق مكانه الرفض، والمسلّم
    // والملغي والمرفوض ما بيتلغوش تاني.
    public void CancelByHakim(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("سبب إلغاء التعهد لازم يتكتب.");
        if (Status != DonationStatus.Verified)
            throw new DomainException("التعهد ده مش مقبول، فمش بيتلغي من هنا.");

        Status = DonationStatus.Cancelled;
        RejectionReason = reason.Trim();
    }
}
