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
    public Guid? ApprovedBy { get; private set; }
    public DateTime? ApprovedAt { get; private set; }
    public Guid? RejectedBy { get; private set; }
    public DateTime? RejectedAt { get; private set; }
    public Guid? ClosedBy { get; private set; }
    public DateTime? ClosedAt { get; private set; }

    // وقت ما الحالة وصلت Fulfilled. بيتصفّر لو الحالة خرجت من Fulfilled.
    public DateTime? FulfilledAt { get; private set; }

    // ملاحظة الإقفال اللي الحكيم بيكتبها وهو بيقفل الحالة (شاشة إقفال الحالة)
    public string? CompletionNote { get; private set; }

    // مكان الحالة: المحافظة والقرية/المركز. اختيارية: الحالات القديمة قيمتها
    // فاضية وبتفضل شغالة زي ما هي، ومفيش أي إنشاء حالة قديم بيتأثر.
    // الفلترة عليها في قايمة الحالات (فلتر «قريب منك» في الموبايل).
    public string? Governorate { get; private set; }
    public string? Village { get; private set; }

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
        Dictionary<string, string>? extraDetails = null)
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

    public void AddAttachment(string fileName, string filePath, string fileType)
    {
        var attachment = new CaseAttachment(Id, fileName, filePath, fileType);

        // المرفق الجديد بيتحط آخر القايمة، والترتيب بيتثبت مع الحفظ
        attachment.SetSortOrder(_attachments.Count);
        _attachments.Add(attachment);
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

        if (!attachment.IsImage)
            throw new DomainException("الصورة الافتراضية لازم تكون صورة، مش ملف PDF.");

        foreach (var other in _attachments)
            other.SetDefault(other.Id == attachmentId);
    }

    // الصورة اللي بتظهر من برا: اللي الحكيم اختارها، ولو لسه مختارش بترجع أول
    // صورة (وبعدها أول مرفق) — نفس سلوك الكروت قبل ما يتضاف الاختيار.
    // دالة مش property عشان EF ما يعتبرهاش navigation على الكيان.
    public CaseAttachment? ResolveDefaultAttachment() =>
        _attachments.FirstOrDefault(a => a.IsDefault)
        ?? _attachments.Where(a => a.IsImage).OrderBy(a => a.SortOrder).ThenBy(a => a.UploadDate).FirstOrDefault()
        ?? _attachments.OrderBy(a => a.SortOrder).ThenBy(a => a.UploadDate).FirstOrDefault();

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
    // تبرع الضيف مستثنى: مجهول ومش مؤكد، فمش بيدخل في رقم بيتعرض للناس
    // ولا في شريط التقدم قبل ما الحكيم يأكد التحويل.
    public decimal PledgedAmountFromDonations =>
        Donations
            .Where(d => d.Type == DonationType.Financial
                        && d.Status == DonationStatus.Pending
                        && !d.IsGuestDonation)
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

    // المتبقي للتعهد: هدف الحالة ناقص المتعهد بيه
    public decimal RemainingToPledge => Math.Max(0, TargetAmount - PledgedAmount);

    // الحالة وصلت الهدف بالتعهدات ولسه مستنية تأكيد الحكيم على التحويلات.
    // محسوبة مش مخزنة، عشان لو تعهد اتحرر ترجع تتفتح لوحدها.
    public bool IsAwaitingConfirmation =>
        Status == CaseStatus.Published && TargetAmount > 0 && PledgedAmount >= TargetAmount;

    // تعهد مبلغ على الحالة: بيسجل فلوس متوقعة من غير ما يلمس المستلم.
    // بيرفض أي مبلغ أكبر من المتبقي عشان الحالة ماتعديش هدفها بتعهدات.
    public void AddPledge(decimal amount)
    {
        if (amount <= 0) throw new DomainException("مبلغ التعهد لازم يكون أكبر من صفر.");
        if (Status != CaseStatus.Published)
            throw new DomainException("مينفعش تعهد على حالة مش منشورة.");
        if (amount > RemainingToPledge)
            throw new DomainException($"المبلغ أكبر من المتبقي للتعهد ({RemainingToPledge}).");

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

    public void AddContribution(decimal amount)
    {
        if (amount <= 0) throw new DomainException("Contribution amount must be positive.");
        if (Status != CaseStatus.Published)
            throw new DomainException("Only published cases can receive contributions.");
        if (Status == CaseStatus.Fulfilled || Status == CaseStatus.Closed)
            throw new DomainException("Case is already fulfilled or closed.");

        CollectedAmount += amount;

        if (CollectedAmount >= TargetAmount)
        {
            TransitionTo(CaseStatus.Fulfilled); // Transition to Fulfilled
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
                // النشر بعد مرحلة البحث بس: الحالة اللي لسه Pending ماينفعش تتنشر
                // قبل ما الباحث يقدم تقريره الميداني.
                if (Status != CaseStatus.Researched)
                    throw new DomainException("الحالة لازم تعدي مرحلة البحث الميداني الأول قبل النشر.");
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
                if (Status == CaseStatus.Closed)
                    throw new DomainException("Case is already closed.");
                // الحالة بتتكمل لما التحصيل يوصل الهدف، أو لما كل بنودها تتسلّم (الحالات العينية)
                if (CollectedAmount < TargetAmount && !AllItemsDelivered)
                    throw new DomainException("Case cannot be fulfilled if collected amount is less than target and not all items are delivered.");
                Status = CaseStatus.Fulfilled;
                FulfilledAt ??= DateTime.UtcNow;
                break;
            
            case CaseStatus.UnableToResearch:
                    Status = CaseStatus.UnableToResearch;
                break;

            case CaseStatus.Closed:
                CloseCase(actorId);
                break;

            case CaseStatus.Pending:
            default:
                throw new DomainException($"Invalid status transition to {nextStatus}");
        }
    }

    public void CloseCase(Guid? actorId = null, string? completionNote = null)
    {
        if (Status == CaseStatus.Closed) throw new DomainException("Case is already closed.");

        // ملاحظة الإقفال بتتحقق قبل أي تعديل، عشان الحالة ما تتقفلش بملاحظة مرفوضة
        var note = completionNote?.Trim();
        if (!string.IsNullOrEmpty(note) && note.Length > 2000)
            throw new DomainException("ملاحظة الإقفال طويلة جدًا (٢٠٠٠ حرف كحد أقصى).");

        if (Status == CaseStatus.Fulfilled) FulfilledAt = null;
        Status = CaseStatus.Closed;
        ClosedBy = actorId;
        ClosedAt = DateTime.UtcNow;

        if (!string.IsNullOrEmpty(note))
            CompletionNote = note;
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

    public void UpdateDescription(string description)
    {
        if (string.IsNullOrWhiteSpace(description))
            throw new DomainException("Case description cannot be empty.");

        Description = description;
    }

}
