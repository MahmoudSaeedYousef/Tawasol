using Microsoft.AspNetCore.Http;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Exceptions;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Domain.Entities;

public class Case
{
    public Guid Id { get; private set; }
    public string Title { get; private set; }
    public string Description { get; private set; }
    public decimal TargetAmount { get; private set; }
    public decimal CollectedAmount { get; set; }

    // المبالغ اللي المتبرعين تعهدوا بيها والحكيم لسه مأكدهاش: فلوس متوقعة،
    // مش مستلمة. بتزيد بالتعهد، وبتنقص لما الحكيم يأكد أو يرفض أو المهلة تخلص.
    public decimal PledgedAmount { get; private set; }
    public int? Priority { get; set; }

    // آخر ميعاد للحالة. null يعني مفيش ميعاد محدد.
    public DateTime? Deadline { get; private set; }
    public CaseStatus Status { get; private set; }
    public CaseItemType CaseType { get; private set; } // 👈 تغيير النوع لـ Enum
    public string? RejectionReason { get; private set; }
    private Dictionary<string, string> _extraDetails = new();
    public IReadOnlyDictionary<string, string> ExtraDetails => _extraDetails;
    public DateTime CreatedAt { get; private set; }

    // لوحة «اللي يظهر للناس» عند الحكيم: اسم المستفيد وبيانات التواصل.
    // القيمة بتتخزن على الحالة، والحجب بيتحسب وقت القراءة حسب دور المشاهد.
    public bool HideName { get; private set; }
    public bool HideContact { get; private set; }

    // إيقاف النشر مش حالة جديدة: الحالة بتفضل Published، والعمود ده بس بيقول
    // هل هي ظاهرة للناس ولا لأ. الافتراضي ظاهرة (والحالات القديمة كلها كده).
    public bool IsPublished { get; private set; } = true;

    // الحالة اللي صاحبها لسه هويته ما اتأكدتش: بتتحفظ وتتراجع عادي، لكن مش ظاهرة
    // لأي حد غير صاحبها والحكيم، ومابتتحسبش في أي إحصائية أو عداد.
    // أول ما الحكيم يوافق على الهوية العلامة بتتشال، والحالة ترجع لقواعد النشر العادية.
    public bool IsAwaitingIdentity { get; private set; }

    // حالة اتعملت لصاحب هويته لسه ما اتأكدتش
    public void HoldForIdentity()
    {
        IsAwaitingIdentity = true;
    }

    // الحكيم أكد هوية صاحبها: العلامة بتتشال
    public void ReleaseIdentityHold()
    {
        IsAwaitingIdentity = false;
    }

    // Location
    public Location? Location { get; private set; }

    // New Administrative Fields
    public Guid CreatedBy { get; private set; }
    public string? IdempotencyKey { get; private set; }

    public void SetIdempotencyKey(string? key) => IdempotencyKey = key;
    public Guid? ApprovedBy { get; private set; }
    public DateTime? ApprovedAt { get; private set; }
    public Guid? RejectedBy { get; private set; }
    public DateTime? RejectedAt { get; private set; }
    // إقفال يدوي كان موجود قبل كده واتشال: الحالة بقت بتتكمل تلقائي (Fulfilled).
    // العمودين دول تاريخيين بس، بيتقروا للصفوف القديمة ومفيش أي كود بيكتبهم تاني.
    public Guid? ClosedBy { get; private set; }
    public DateTime? ClosedAt { get; private set; }

    // وقت ما الحالة وصلت Fulfilled. بيتصفّر لو الحالة خرجت من Fulfilled.
    public DateTime? FulfilledAt { get; private set; }

    // ملاحظة الإقفال اللي الحكيم كان بيكتبها في شاشة الإقفال اليدوي.
    // تاريخية بس: شاشة الإقفال اتشالت، ومفيش كود بيكتب الحقل ده تاني.
    public string? CompletionNote { get; private set; }

    // مكان الحالة: المحافظة والقرية/المركز. اختيارية: الحالات القديمة قيمتها
    // فاضية وبتفضل شغالة زي ما هي، ومفيش أي إنشاء حالة قديم بيتأثر.
    // الفلترة عليها في قايمة الحالات (فلتر «قريب منك» في الموبايل).
    public string? Governorate { get; private set; }
    public string? Village { get; private set; }

    // وسيلة تواصل المستفيد وعنوانه (قرار 2026-12-16): إجباريان عند
    // الإنشاء عشان الباحث يوصل للحالة، وبيانات تواصل حساسة لا تظهر
    // للعامة أبداً — صاحب الحالة والباحث المسؤول والحكيم فقط.
    // الحالات القديمة قيمتها null (اتعملت قبل الإلزام).
    public string? BeneficiaryContact { get; private set; }
    public string? BeneficiaryAddress { get; private set; }

    // إقرار مقدّم الحالة إنه أخذ موافقة المستفيد (خصوصاً عند التقديم
    // عن الغير): إجباري true عند الإنشاء، وبيتحفظ على الحالة كسجل.
    // الحالات القديمة false (اتعملت قبل الإقرار).
    public bool ConsentAcknowledged { get; private set; }

    // تعيين مكان الحالة. المسافات بتتشال، والنص الفاضي بيبقى null،
    // وأي قيمة أطول من حد العمود بتترفض (PlaceName).
    public void SetPlace(string? governorate, string? village)
    {
        Governorate = PlaceName.Normalize(governorate, "المحافظة");
        Village = PlaceName.Normalize(village, "القرية");
    }

    private readonly List<CaseAttachment> _attachments = [];
    public IReadOnlyCollection<CaseAttachment> Attachments => _attachments.AsReadOnly();

    private readonly List<CaseItem> _items = [];
    public IReadOnlyCollection<CaseItem> Items => _items.AsReadOnly();

    // البنود بتتحمّل مع الحالة من الريبو. لو مش متحمّلة بترجع false، وساعتها التحقق المالي هو اللي بيحكم.
    public bool AllItemsDelivered => _items.Count > 0 && _items.All(i => i.Status == CaseItemStatus.Delivered);
    
    public List<Donation> Donations { get; set; } = [];
    private readonly List<VerificationReport> _verificationReports = [];
    public IReadOnlyCollection<VerificationReport> VerificationReports => _verificationReports.AsReadOnly();
    private Case()
    {
    } 

    public Case(string title, string description,int? priority, decimal targetAmount, CaseItemType caseType, Guid createdBy, Location? location = null,
        Dictionary<string, string>? extraDetails = null,
        string? beneficiaryContact = null, string? beneficiaryAddress = null,
        bool consentAcknowledged = false)
    {
        Id = Guid.NewGuid();
        Title = title;
        Description = description;
        TargetAmount = targetAmount;
        CaseType = caseType;
        Priority = priority;
        Status = CaseStatus.Pending;
        CollectedAmount = 0;
        _extraDetails = extraDetails ?? new();
        CreatedAt = DateTime.UtcNow;
        CreatedBy = createdBy; // Initialize CreatedBy
        Location = location;
        BeneficiaryContact = string.IsNullOrWhiteSpace(beneficiaryContact) ? null : beneficiaryContact.Trim();
        BeneficiaryAddress = string.IsNullOrWhiteSpace(beneficiaryAddress) ? null : beneficiaryAddress.Trim();
        ConsentAcknowledged = consentAcknowledged;
    }

    public void UpdateLocation(Location location)
    {
        Location = location;
    }

    public void AddItem(string name, string description, CaseItemType type, int targetAmount, decimal estimatedCost = 0)
    {
        var newItem = new CaseItem(Id, name, description, type, targetAmount);
        _items.Add(newItem);
    }

    public void AddAttachment(string fileName, string filePath, string fileType,
        CaseAttachmentKind kind = CaseAttachmentKind.Display)
    {
        var attachment = new CaseAttachment(Id, fileName, filePath, fileType, kind);

        // المرفق الجديد بيتحط آخر القايمة، والترتيب بيتثبت مع الحفظ
        attachment.SetSortOrder(_attachments.Count);
        _attachments.Add(attachment);
    }

    // إعادة تصنيف مرفق (الحكيم بس من الـendpoint): صورة عرض أو مستند
    // إثبات. بيصلح تصنيف المرفقات القديمة اللي الـmigration صنّفها
    // بالحذر، والمستند بيفقد الغلاف فوراً لو كان مختاراً.
    public bool SetAttachmentKind(Guid attachmentId, CaseAttachmentKind kind)
    {
        if (attachmentId == Guid.Empty)
            return false;

        var attachment = _attachments.FirstOrDefault(a => a.Id == attachmentId);
        if (attachment == null)
            return false;

        attachment.SetKind(kind);
        return true;
    }

    // ترتيب صور الحالة: القايمة لازم تكون كل صور الحالة مرة واحدة بالظبط،
    // وبنحفظ الترتيب كأرقام متسلسلة عشان يتحفظ مع الحالة ويتقرا في كل الردود.
    public void ReorderAttachments(IReadOnlyList<Guid> orderedIds)
    {
        // معرّف فاضي مش مرفق، ومينفعش يعدي في قايمة الترتيب
        if (orderedIds != null && orderedIds.Any(id => id == Guid.Empty))
            throw new DomainException("فيه معرّف مرفق فاضي في قايمة الترتيب.");

        if (orderedIds == null
            || orderedIds.Count != _attachments.Count
            || orderedIds.Distinct().Count() != orderedIds.Count
            || _attachments.Any(a => !orderedIds.Contains(a.Id)))
        {
            throw new DomainException("ترتيب الصور لازم يشمل كل صور الحالة مرة واحدة، من غير تكرار أو نقص.");
        }

        for (var index = 0; index < orderedIds.Count; index++)
            _attachments.First(a => a.Id == orderedIds[index]).SetSortOrder(index);
    }

    // الصورة الافتراضية اللي بتظهر للحالة من برا: صورة واحدة بس في الحالة،
    // والاختيار على الصور بس مش على ملفات الـ PDF.
    public void SetDefaultAttachment(Guid attachmentId)
    {
        if (attachmentId == Guid.Empty)
            throw new DomainException("معرّف المرفق مطلوب.");

        var attachment = _attachments.FirstOrDefault(a => a.Id == attachmentId);
        if (attachment == null)
            throw new DomainException("المرفق مش تابع للحالة دي.");

        if (attachment.IsEvidence)
            throw new DomainException("مستند الإثبات ما ينفعش يبقى صورة الغلاف.");

        if (!attachment.IsImage)
            throw new DomainException("الصورة الافتراضية لازم تكون صورة، مش ملف PDF.");

        foreach (var other in _attachments)
            other.SetDefault(other.Id == attachmentId);
    }

    // الصورة اللي بتظهر من برا: اللي الحكيم اختارها من صور العرض، ولو
    // لسه مختارش بترجع أول صورة عرض. مستند الإثبات عمره ما يبقى غلاف،
    // ولو مفيش صورة عرض بترجع null (الموبايل بيعرض رسمة شمس القرية).
    // دالة مش property عشان EF ما يعتبرهاش navigation على الكيان.
    public CaseAttachment? ResolveDefaultAttachment() =>
        _attachments.FirstOrDefault(a => a.IsDefault && a.IsDisplay && a.IsImage)
        ?? _attachments.Where(a => a.IsDisplay && a.IsImage)
            .OrderBy(a => a.SortOrder).ThenBy(a => a.UploadDate).FirstOrDefault();

    // يحذف مرفقاً واحداً ويرجع مساراته المحفوظة (الصورة نفسها، والأصل قبل الطمس
    // لو موجود) عشان تتحذف من التخزين، أو null لو المرفق مش تابع للحالة دي
    public IReadOnlyList<string>? RemoveAttachment(Guid attachmentId)
    {
        // معرّف فاضي مش مرفق: قبل كده كان بيلقط أول مرفق في القايمة ويحذفه
        if (attachmentId == Guid.Empty)
            return null;

        var attachment = _attachments.FirstOrDefault(a => a.Id == attachmentId);
        if (attachment == null)
            return null;

        _attachments.Remove(attachment);

        var paths = new List<string> { attachment.FilePath };
        if (!string.IsNullOrEmpty(attachment.OriginalFilePath))
            paths.Add(attachment.OriginalFilePath!);

        return paths;
    }

    // المتعهد بيه محسوب من التبرعات نفسها: مجموع التبرعات المالية المعلقة.
    // ده اللي بيتعرض في الرد، عشان مايفرقش لو العمود اتأخر أو اتملا بباك-فيل.
    // تبرع الضيف المعلق داخل في المجموع: بوابة التعهد (SumPendingByCase)
    // بتحسبه وبيقفل المتبقي، فلو اتستثنى هنا الحالة تعرض «متبقي متاح»
    // وزر تبرع مفتوح، وأي دفع يرجع فائض «حد دفع قبلك» كل مرة. الرقم
    // إجمالي بس، مفيهوش أي هوية، وعدد المتبرعين لسه بيستثني الضيف
    // المعلق لحد ما الحكيم يأكده.
    public decimal PledgedAmountFromDonations =>
        Donations
            .Where(d => d.Type == DonationType.Financial
                        && d.Status == DonationStatus.Pending)
            .Sum(d => d.Amount ?? 0);

    // عدد المتبرعين: المتبرع المسجل بيتحسب مرة واحدة مهما تبرع، وتبرع الضيف
    // بيتحسب متبرع لوحده بس بعد ما الحكيم يأكد التحويل. المعلق مش داخل الحساب.
    public int DonorsCount =>
        Donations.Where(d => d.DonorId.HasValue).Select(d => d.DonorId!.Value).Distinct().Count()
        + Donations.Count(d => d.IsGuestDonation
                               && d.Status is DonationStatus.Verified or DonationStatus.Delivered);

    // إصلاح العمود من التبرعات: بيتنادى قبل التعهد الجديد عشان البوابة تشوف
    // الحقيقة لو العمود قديم أو ناقص
    public void SetPledgedAmount(decimal pledgedAmount)
    {
        if (pledgedAmount < 0) throw new DomainException("المتعهد بيه مينفعش يكون بالسالب.");

        PledgedAmount = pledgedAmount;
    }

    // المتبقي للتعهد: الهدف ناقص المحصّل فعلياً وناقص المتعهد بيه تحت
    // المراجعة. المحصّل لازم يتطرح، وإلا بعد تأكيد جزئي المتبقي يرجع
    // لكامل الهدف والحالة تعدّي هدفها بتعهدات جديدة.
    public decimal RemainingToPledge =>
        Math.Max(0, TargetAmount - CollectedAmount - PledgedAmount);

    // الحالة اتغطى هدفها بالمحصّل والتعهدات ولسه مستنية تأكيد الحكيم على
    // التحويلات المعلقة. محسوبة مش مخزنة، عشان لو تعهد اتحرر ترجع تتفتح.
    public bool IsAwaitingConfirmation =>
        Status == CaseStatus.Published && TargetAmount > 0
        && CollectedAmount + PledgedAmount >= TargetAmount;

    // تعهد مبلغ على الحالة: بيسجل فلوس متوقعة من غير ما يلمس المستلم.
    // بيرفض أي مبلغ أكبر من المتبقي عشان الحالة ماتعديش هدفها بتعهدات.
    public void AddPledge(decimal amount)
    {
        if (amount <= 0) throw new DomainException("مبلغ التعهد لازم يكون أكبر من صفر.");
        if (Status != CaseStatus.Published)
            throw new DomainException("مينفعش تعهد على حالة مش منشورة.");
        if (amount > RemainingToPledge)
            throw new DomainException($"المبلغ أكبر من المتبقي على الحالة ({RemainingToPledge}).");

        PledgedAmount += amount;
    }

    // تحرير تعهد (رفض من الحكيم أو انتهاء المهلة): المبلغ بيرجع للمتبقي
    public void ReleasePledge(decimal amount)
    {
        if (amount <= 0) throw new DomainException("مبلغ التحرير لازم يكون أكبر من صفر.");
        if (amount > PledgedAmount)
            throw new DomainException("المبلغ أكبر من إجمالي المتعهد بيه.");

        PledgedAmount -= amount;
    }

    // تأكيد وصول تحويل متعهد بيه: بيتشال من المتعهد ويدخل في المستلم،
    // ولو المستلم وصل الهدف الحالة بتبقى Fulfilled (نفس قاعدة AddContribution).
    public void ConfirmPledge(decimal amount)
    {
        if (amount <= 0) throw new DomainException("مبلغ التأكيد لازم يكون أكبر من صفر.");

        // تبرعات قديمة ممكن تكون مش محسوبة في المتعهد بيه (قبل الباك-فيل)،
        // فبننقص اللي موجود من غير ما نرفض التأكيد
        PledgedAmount = Math.Max(0, PledgedAmount - amount);
        AddContribution(amount);
    }

    // تأكيد مبلغ مستلم. الحالة المنشورة بتقبل، واللي اتكملت كمان بتقبل:
    // فلوس وصلت بعد ما الهدف اتغطى بتتسجل في المستلم والحالة تفضل Fulfilled،
    // بدل ما التأكيد يفشل والترانزاكشن كله يرجع وتضيع فلوس متأكدة.
    public void AddContribution(decimal amount)
    {
        if (amount <= 0) throw new DomainException("Contribution amount must be positive.");
        if (Status != CaseStatus.Published && Status != CaseStatus.Fulfilled)
            throw new DomainException("Only published or fulfilled cases can receive contributions.");

        CollectedAmount += amount;

        // الإكمال بيحصل مرة واحدة، ومن المنشورة بس
        if (Status == CaseStatus.Published && CollectedAmount >= TargetAmount)
        {
            TransitionTo(CaseStatus.Fulfilled);
        }
    }

    // public void SubmitResearch(Guid researcherId, string fieldNotes, bool isUrgent, IFormFileCollection? photos)
    // {
    //     if (Status != CaseStatus.Pending && Status != CaseStatus.NeedsResearch && Status != CaseStatus.Researched)
    //         throw new DomainException("Case is not in a state that allows research submission.");
    //
    //     var report = new VerificationReport(Id, researcherId, fieldNotes, isUrgent);
    //
    //     TransitionTo(CaseStatus.Researched, report: report);
    //
    //     _verificationReports.Add(report); 
    // }
    // public void SubmitResearch(VerificationReport report)
    // {
    //     if (Status != CaseStatus.Pending && Status != CaseStatus.NeedsResearch && Status != CaseStatus.Researched)
    //         throw new DomainException("Case is not in a state that allows research submission.");
    //
    //     if (report == null)
    //         throw new DomainException("A Case cannot move to Researched status without a VerificationReport.");
    //
    //     _verificationReports.Add(report); 
    //
    //     Status = CaseStatus.Researched;
    // }
    public void SubmitResearch(VerificationReport report)
    {
        if (Status != CaseStatus.Pending && Status != CaseStatus.NeedsResearch && Status != CaseStatus.Researched)
            throw new DomainException("Case is not in a state that allows research submission.");
    
        if (report == null)
            throw new DomainException("A Case cannot move to Researched status without a VerificationReport.");

        _verificationReports.Add(report); 

        Status = CaseStatus.Researched;
    }

    public void TransitionTo(CaseStatus nextStatus, string? rejectionReason = null, VerificationReport? report = null,
        Guid? actorId = null)
    {
        // الخروج من Fulfilled بيصفّر وقت الاكتمال
        if (Status == CaseStatus.Fulfilled && nextStatus != CaseStatus.Fulfilled)
            FulfilledAt = null;

        switch (nextStatus)
        {
            case CaseStatus.NeedsResearch:
                if (Status != CaseStatus.Pending && Status != CaseStatus.Researched)
                    throw new DomainException("Only pending or researched cases can be NeedsResearch.");
                Status = CaseStatus.NeedsResearch;
                break;
            
            case CaseStatus.Researched:
                if (Status != CaseStatus.NeedsResearch && Status != CaseStatus.Researched && Status != CaseStatus.Pending)
                    throw new DomainException("Only Pending or NeedsResearch cases can be researched");
                
                if (report != null)
                {
                    _verificationReports.Add(report);
                }
                Status = CaseStatus.Researched;
                break;

            case CaseStatus.Published:
                // البحث الميداني اختياري: الحكيم بينشر الحالة من Pending على طول
                // لو مش محتاجة بحث، أو من NeedsResearch/Researched/UnableToResearch
                // بعد ما يطلب بحث. المحسومة بس (مرفوضة أو مكتملة) والمنشورة
                // بالفعل هي اللي مابتنشرش تاني.
                if (Status is CaseStatus.Rejected or CaseStatus.Fulfilled or CaseStatus.Published)
                    throw new DomainException("الحالة دي مابتنشرش تاني (مرفوضة أو مكتملة أو منشورة بالفعل).");
                Status = CaseStatus.Published;
                RejectionReason = null;
                ApprovedBy = actorId; // Set ApprovedBy
                ApprovedAt = DateTime.UtcNow; // Set ApprovedAt
                break;

            case CaseStatus.Rejected:
                // الرفض من غير سبب مش مسموح: السبب بيروح للمستفيد في إشعار
                if (string.IsNullOrWhiteSpace(rejectionReason))
                    throw new DomainException("سبب الرفض مطلوب.");
                Status = CaseStatus.Rejected;
                RejectionReason = rejectionReason;
                RejectedBy = actorId; 
                RejectedAt = DateTime.UtcNow; 
                break;

            case CaseStatus.Fulfilled:
                // الحالة بتتكمل لما التحصيل يوصل الهدف، أو لما كل بنودها تتسلّم (الحالات العينية)
                if (CollectedAmount < TargetAmount && !AllItemsDelivered)
                    throw new DomainException("Case cannot be fulfilled if collected amount is less than target and not all items are delivered.");
                Status = CaseStatus.Fulfilled;
                FulfilledAt ??= DateTime.UtcNow;
                break;
            
            case CaseStatus.UnableToResearch:
                    Status = CaseStatus.UnableToResearch;
                break;

            case CaseStatus.Pending:
            default:
                throw new DomainException($"Invalid status transition to {nextStatus}");
        }
    }

    // ضبط آخر ميعاد للحالة (من شاشة تعديل الحالة عند الحكيم).
    public void SetDeadline(DateTime? deadline)
    {
        Deadline = deadline;
    }

    // ضبط اللي يظهر للناس: حجب الاسم و/أو بيانات التواصل.
    public void SetVisibility(bool hideName, bool hideContact)
    {
        HideName = hideName;
        HideContact = hideContact;
    }

    // إيقاف النشر أو إرجاعه. الإيقاف لحالة منشورة بس، والـ Status مبيتغيرش.
    public void SetPublishState(bool isPublished)
    {
        if (!isPublished && Status != CaseStatus.Published)
            throw new DomainException("Only published cases can be hidden from publishing.");

        IsPublished = isPublished;
    }

    // استبدال ملف مرفق بالنسخة المطموسة. الأصل الأول بيتحفظ كمرجع للحكيم،
    // وباقي الاستبدالات بتمسح النسخة المطموسة القديمة. pathToDelete هو المسار
    // اللي لازم يتمسح من التخزين بعد نجاح الحفظ (null = مفيش حاجة تتمسح،
    // لأن المسار القديم اتحفظ كأصل). بيرجع false لو المرفق مش موجود.
    public bool TryReplaceAttachment(Guid attachmentId, string fileName, string filePath, string fileType, out string? pathToDelete)
    {
        pathToDelete = null;

        // معرّف فاضي مش مرفق: قبل كده كان بيلقط أول مرفق ويستبدل صورته
        if (attachmentId == Guid.Empty)
            return false;

        var attachment = _attachments.FirstOrDefault(a => a.Id == attachmentId);
        if (attachment == null)
            return false;

        var oldPath = attachment.FilePath;
        var keptAsOriginal = attachment.KeepAsOriginal(attachment.FileName, oldPath, attachment.FileType);

        attachment.ReplaceFile(fileName, filePath, fileType);

        if (!keptAsOriginal)
            pathToDelete = oldPath;

        return true;
    }

    // مفاتيح ExtraDetails العامة اللي بتفضل بعد حذف حساب صاحب الحالة:
    // نفس قائمة العرض العام في CaseVisibility (Application)، من غير اسم
    // المستفيد. أي مفتاح تاني (تواصل، دخل، أرقام ملفات وقضايا) بيتمسح.
    private static readonly HashSet<string> PublicExtraDetailKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "aidType", "familyMembers", "HospitalName",
        "TreatmentType", "InvoiceAmount", "DueDate", "SettlementAmount"
    };

    // حذف حساب صاحب الحالة: الحالة بتفضل كسجل مالي/تشغيلي للجنة
    // (الهدف والمحصّل والبنود وإثبات التسليم)، لكن الاسم والتواصل
    // بيتحجبوا إجبارياً، والتفاصيل الحساسة والموقع الدقيق بيتمسحوا.
    // نص الحالة ومرفقاتها وتقاريرها سجل لجنة معتمد، وحذف بيانات
    // المستفيد نفسه مسار منفصل عبر الدعم زي ما الشروط بتقول.
    public void AnonymizeCreator()
    {
        HideName = true;
        HideContact = true;
        Location = null;
        BeneficiaryContact = null;
        BeneficiaryAddress = null;
        IdempotencyKey = null;
        _extraDetails = _extraDetails
            .Where(pair => PublicExtraDetailKeys.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
    }

    public void UpdateExtraDetails(Dictionary<string, string> details)
    {
        _extraDetails = details ?? throw new DomainException("Details cannot be null.");
    }

    public void UpdateTitle(string title)
    {
        var trimmed = title.Trim();

        if (trimmed.Length == 0)
            throw new DomainException("Case title is required.");

        if (trimmed.Length > 200)
            throw new DomainException("Case title cannot exceed 200 characters.");

        Title = trimmed;
    }

    // سقف طول وصف الحالة، نفس السقف اللي في شاشة التعديل في الموبايل
    public const int MaxDescriptionLength = 4000;

    // تعديل وصف الحالة من شاشة الحكيم: المسافات اللي على الأطراف بتتشال،
    // والفاضي مرفوض، والأطول من السقف مرفوض برسالة واضحة بدل ما يتخزن
    // نص أطول من اللي الواجهة بتسمح بيه.
    public void UpdateDescription(string description)
    {
        var trimmed = description?.Trim();

        if (string.IsNullOrEmpty(trimmed))
            throw new DomainException("Case description cannot be empty.");

        if (trimmed.Length > MaxDescriptionLength)
            throw new DomainException($"وصف الحالة أطول من {MaxDescriptionLength} حرف.");

        Description = trimmed;
    }

}
