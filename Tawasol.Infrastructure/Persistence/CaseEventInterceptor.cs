using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;

namespace Tawasol.Infrastructure.Persistence;

// نقطة واحدة لتسجيل أحداث الحالة: بيشتغل جوه أي SaveChanges، فمفيش مسار كتابة بيفلت.
// الحدث بيتضاف في نفس الحفظ ونفس الـtransaction اللي عدّل البيانات، فلو الحفظ فشل مفيش حدث نصّ.
public sealed class CaseEventInterceptor(
    ICurrentUser currentUser,
    ICaseEventCollector collector) : SaveChangesInterceptor
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken ct = default)
    {
        if (eventData.Context is AppDbContext context)
            await RecordAsync(context, ct);

        return result;
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        if (eventData.Context is AppDbContext context)
            RecordAsync(context, CancellationToken.None, allowQuery: false).GetAwaiter().GetResult();

        return result;
    }

    private async Task RecordAsync(AppDbContext context, CancellationToken ct, bool allowQuery = true)
    {
        var events = new List<CaseEvent>(collector.TakeAll());

        // الحدث اللي جه من الهاندلر مالوش فاعل، فبياخده من نفس مصدر باقي الأحداث
        foreach (var collected in events)
            collected.SetActor(currentUser.UserId, currentUser.Role);

        var entries = context.ChangeTracker
            .Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Where(e => e.Entity is not CaseEvent)
            .ToList();

        if (entries.Count > 0)
        {
            // التعهدات العينية مربوطة بالبند مش بالحالة، فبنحوّل معرّف البند لمعرّف الحالة
            var itemIds = entries
                .Select(e => e.Entity)
                .OfType<InKindDonation>()
                .Select(d => d.CaseItemId)
                .Distinct()
                .ToList();

            var itemToCase = await ResolveItemCasesAsync(context, itemIds, ct, allowQuery);

            foreach (var entry in entries)
                events.AddRange(BuildEvents(entry, itemToCase));
        }

        // الحالة اللي بتتحذف نهائياً: أحداثها هتتشال معاها بالكاسكيد، فمش بنكتبها أصلاً
        var deletedCaseIds = entries
            .Where(e => e.State == EntityState.Deleted && e.Entity is Case)
            .Select(e => ((Case)e.Entity).Id)
            .ToHashSet();

        if (deletedCaseIds.Count > 0)
            events.RemoveAll(ev => deletedCaseIds.Contains(ev.CaseId));

        if (events.Count > 0)
            context.CaseEvents.AddRange(events);
    }

    private List<CaseEvent> BuildEvents(EntityEntry entry, Dictionary<Guid, Guid> itemToCase)
    {
        var events = new List<CaseEvent>();
        var actorId = currentUser.UserId;
        var actorRole = currentUser.Role;

        switch (entry.Entity)
        {
            case Case entity:
                BuildCaseEvents(entry, entity, events, actorId, actorRole);
                break;

            case CaseItem entity:
                if (entry.State == EntityState.Added)
                {
                    events.Add(New(entity.CaseId, CaseEventTypes.ItemAdded,
                        $"تمت إضافة بند «{entity.Name}» بكمية {entity.TargetAmount}.",
                        actorId, actorRole, null, null, CaseEventEntities.CaseItem, entity.Id,
                        new { name = entity.Name, target = entity.TargetAmount }));
                }
                else if (entry.State == EntityState.Deleted)
                {
                    events.Add(New(entity.CaseId, CaseEventTypes.ItemRemoved,
                        $"تم حذف بند «{entity.Name}».",
                        actorId, actorRole, null, null, CaseEventEntities.CaseItem, entity.Id,
                        new { name = entity.Name }));
                }
                else
                {
                    var itemStatus = entry.Property(nameof(CaseItem.Status));
                    if (HasChanged(itemStatus) && entity.Status.ToString() == "Delivered")
                    {
                        events.Add(New(entity.CaseId, CaseEventTypes.ItemDelivered,
                            $"تم تسليم بند «{entity.Name}» بالكامل ({entity.FulfilledAmount} من {entity.TargetAmount}).",
                            actorId, actorRole, itemStatus.OriginalValue?.ToString(), itemStatus.CurrentValue?.ToString(),
                            CaseEventEntities.CaseItem, entity.Id,
                            new { name = entity.Name, fulfilled = entity.FulfilledAmount, target = entity.TargetAmount }));
                    }

                    var pledged = entry.Property(nameof(CaseItem.PledgedAmount));
                    var fulfilled = entry.Property(nameof(CaseItem.FulfilledAmount));
                    if (HasChanged(pledged) || HasChanged(fulfilled))
                    {
                        events.Add(New(entity.CaseId, CaseEventTypes.ItemUpdated,
                            $"تم تحديث بند «{entity.Name}»: متعهد به {entity.PledgedAmount}، تم تسليمه {entity.FulfilledAmount}.",
                            actorId, actorRole, null, null, CaseEventEntities.CaseItem, entity.Id,
                            new
                            {
                                name = entity.Name,
                                pledgedFrom = pledged.OriginalValue,
                                pledgedTo = entity.PledgedAmount,
                                fulfilledFrom = fulfilled.OriginalValue,
                                fulfilledTo = entity.FulfilledAmount
                            }));
                    }
                }
                break;

            case CaseAttachment entity:
                if (entry.State == EntityState.Added)
                {
                    events.Add(New(entity.CaseId, CaseEventTypes.AttachmentAdded,
                        $"تمت إضافة مرفق «\u2066{entity.FileName}\u2069» للحالة.",
                        actorId, actorRole, null, null, CaseEventEntities.CaseAttachment, entity.Id,
                        new { fileName = entity.FileName }));
                }
                else if (entry.State == EntityState.Deleted)
                {
                    events.Add(New(entity.CaseId, CaseEventTypes.AttachmentRemoved,
                        $"تم حذف مرفق «\u2066{entity.FileName}\u2069» من الحالة.",
                        actorId, actorRole, null, null, CaseEventEntities.CaseAttachment, entity.Id,
                        new { fileName = entity.FileName }));
                }
                break;

            case VerificationReport entity:
                if (entry.State == EntityState.Added)
                {
                    events.Add(New(entity.CaseId, CaseEventTypes.ReportSubmitted,
                        entity.IsUrgent ? "تم رفع تقرير بحث ميداني (عاجل)." : "تم رفع تقرير بحث ميداني.",
                        actorId, actorRole, null, null, CaseEventEntities.VerificationReport, entity.Id,
                        new { isUrgent = entity.IsUrgent }));
                }
                break;

            case Donation entity:
                if (entity.CaseId is not Guid donationCaseId) break;

                if (entry.State == EntityState.Added)
                {
                    events.Add(New(donationCaseId, CaseEventTypes.DonationCreated,
                        $"تم تسجيل تبرع بمبلغ {entity.Amount ?? 0}.",
                        actorId, actorRole, null, null, CaseEventEntities.Donation, entity.Id,
                        new { amount = entity.Amount, status = entity.Status.ToString() }));
                }
                else if (entry.State == EntityState.Deleted)
                {
                    events.Add(New(donationCaseId, CaseEventTypes.DonationDeleted,
                        "تم حذف تبرع مالي من الحالة.",
                        actorId, actorRole, null, null, CaseEventEntities.Donation, entity.Id,
                        new { amount = entity.Amount }));
                }
                else
                {
                    var status = entry.Property(nameof(Donation.Status));
                    if (HasChanged(status))
                    {
                        var from = status.OriginalValue?.ToString();
                        var to = entity.Status.ToString();
                        events.Add(New(donationCaseId, CaseEventTypes.DonationStatusChanged,
                            $"تغيّرت حالة تبرع بمبلغ {entity.Amount ?? 0} من {StatusLabel(from)} إلى {StatusLabel(to)}.",
                            actorId, actorRole, from, to, CaseEventEntities.Donation, entity.Id,
                            new { amount = entity.Amount }));
                    }
                }
                break;

            case InKindDonation entity:
                if (!itemToCase.TryGetValue(entity.CaseItemId, out var inKindCaseId)) break;

                if (entry.State == EntityState.Added)
                {
                    events.Add(New(inKindCaseId, CaseEventTypes.PledgeCreated,
                        $"تم تسجيل تعهد عيني بكمية {entity.Quantity}.",
                        actorId, actorRole, null, null, CaseEventEntities.InKindDonation, entity.Id,
                        new { quantity = entity.Quantity, status = entity.Status.ToString() }));
                }
                else if (entry.State == EntityState.Deleted)
                {
                    events.Add(New(inKindCaseId, CaseEventTypes.PledgeDeleted,
                        $"تم حذف تعهد عيني بكمية {entity.Quantity}.",
                        actorId, actorRole, null, null, CaseEventEntities.InKindDonation, entity.Id,
                        new { quantity = entity.Quantity }));
                }
                else
                {
                    var status = entry.Property(nameof(InKindDonation.Status));
                    if (HasChanged(status))
                    {
                        var from = status.OriginalValue?.ToString();
                        var to = entity.Status.ToString();
                        events.Add(New(inKindCaseId, CaseEventTypes.PledgeStatusChanged,
                            $"تغيّرت حالة تعهد عيني بكمية {entity.Quantity} من {StatusLabel(from)} إلى {StatusLabel(to)}.",
                            actorId, actorRole, from, to, CaseEventEntities.InKindDonation, entity.Id,
                            new
                            {
                                quantity = entity.Quantity,
                                deliveryPhotoUrl = entity.DeliveryPhotoUrl,
                                locationVerificationSkipped = entity.LocationVerificationSkipped
                            }));
                    }
                }
                break;
        }

        return events;
    }

    private static void BuildCaseEvents(
        EntityEntry entry,
        Case entity,
        List<CaseEvent> events,
        Guid? actorId,
        string? actorRole)
    {
        if (entry.State == EntityState.Added)
        {
            events.Add(New(entity.Id, CaseEventTypes.CaseCreated,
                $"تم إنشاء الحالة «{entity.Title}».",
                actorId, actorRole, null, entity.Status.ToString(), CaseEventEntities.Case, entity.Id,
                new { title = entity.Title, targetAmount = entity.TargetAmount, caseType = entity.CaseType.ToString() }));
            return;
        }

        var status = entry.Property(nameof(Case.Status));
        if (HasChanged(status))
        {
            var from = status.OriginalValue?.ToString();
            var to = entity.Status.ToString();
            var (eventType, summary) = DescribeStatusChange(from, to, entity.RejectionReason, entity.AllItemsDelivered);

            // وقت الاكتمال بيتحفظ في بيانات الحدث، عشان السجل يعرضه من غير ما يقرا الحالة نفسها
            object? statusData = null;
            if (!string.IsNullOrWhiteSpace(entity.RejectionReason))
                statusData = new { reason = entity.RejectionReason };
            else if (to == "Fulfilled")
                statusData = new { fulfilledAt = entity.FulfilledAt };

            events.Add(New(entity.Id, eventType, summary,
                actorId, actorRole, from, to, CaseEventEntities.Case, entity.Id, statusData));
        }

        var title = entry.Property(nameof(Case.Title));
        if (HasChanged(title))
        {
            var from = title.OriginalValue?.ToString();
            events.Add(New(entity.Id, CaseEventTypes.TitleUpdated,
                $"تم تغيير عنوان الحالة من «{from}» إلى «{entity.Title}».",
                actorId, actorRole, null, null, CaseEventEntities.Case, entity.Id,
                new { fromValue = from, toValue = entity.Title }));
        }

        var description = entry.Property(nameof(Case.Description));
        if (HasChanged(description))
        {
            events.Add(New(entity.Id, CaseEventTypes.DescriptionUpdated,
                "تم تعديل وصف الحالة.",
                actorId, actorRole, null, null, CaseEventEntities.Case, entity.Id, null));
        }

        var target = entry.Property(nameof(Case.TargetAmount));
        if (HasChanged(target))
        {
            events.Add(New(entity.Id, CaseEventTypes.TargetAmountUpdated,
                $"تم تغيير المبلغ المستهدف من {target.OriginalValue} إلى {entity.TargetAmount}.",
                actorId, actorRole, null, null, CaseEventEntities.Case, entity.Id,
                new { fromValue = target.OriginalValue, toValue = entity.TargetAmount }));
        }

        // إيقاف النشر/إرجاعه: مش تغيير حالة، فله سطر لوحده في السجل.
        var published = entry.Property(nameof(Case.IsPublished));
        if (HasChanged(published))
        {
            events.Add(New(entity.Id,
                entity.IsPublished ? CaseEventTypes.CasePublishRestored : CaseEventTypes.CasePublishSuspended,
                entity.IsPublished
                    ? "تمت إعادة نشر الحالة وأصبحت ظاهرة للناس."
                    : "تم إيقاف نشر الحالة وإخفاؤها عن الناس.",
                actorId, actorRole, null, null, CaseEventEntities.Case, entity.Id,
                new { isPublished = entity.IsPublished }));
        }

        // الأولوية: الحكيم بيحوّل الحالة لمستعجلة أو عادية من شاشة التفاصيل.
        var priority = entry.Property(nameof(Case.Priority));
        if (HasChanged(priority))
        {
            events.Add(New(entity.Id, CaseEventTypes.UrgencyChanged,
                entity.IsUrgent()
                    ? "تم تحويل الحالة إلى مستعجلة."
                    : "تم إلغاء استعجال الحالة.",
                actorId, actorRole, priority.OriginalValue?.ToString(), priority.CurrentValue?.ToString(),
                CaseEventEntities.Case, entity.Id,
                new { priorityFrom = priority.OriginalValue, priorityTo = priority.CurrentValue }));
        }
    }

    private static async Task<Dictionary<Guid, Guid>> ResolveItemCasesAsync(
        AppDbContext context,
        List<Guid> itemIds,
        CancellationToken ct,
        bool allowQuery)
    {
        var map = new Dictionary<Guid, Guid>();
        if (itemIds.Count == 0) return map;

        // الأول من الكيانات المتتبعة، من غير أي استعلام
        foreach (var tracked in context.ChangeTracker.Entries<CaseItem>())
        {
            if (itemIds.Contains(tracked.Entity.Id))
                map[tracked.Entity.Id] = tracked.Entity.CaseId;
        }

        var missing = itemIds.Where(id => !map.ContainsKey(id)).ToList();
        if (missing.Count == 0) return map;

        if (allowQuery)
        {
            var rows = await context.CaseItems
                .AsNoTracking()
                .Where(i => missing.Contains(i.Id))
                .Select(i => new { i.Id, i.CaseId })
                .ToListAsync(ct);

            foreach (var row in rows)
                map[row.Id] = row.CaseId;
        }
        else
        {
            foreach (var id in missing)
            {
                var item = context.CaseItems.AsNoTracking().FirstOrDefault(i => i.Id == id);
                if (item != null) map[id] = item.CaseId;
            }
        }

        return map;
    }

    private static bool HasChanged(PropertyEntry property) =>
        property.IsModified && !Equals(property.OriginalValue, property.CurrentValue);

    private static CaseEvent New(
        Guid caseId,
        string eventType,
        string summary,
        Guid? actorId,
        string? actorRole,
        string? fromStatus,
        string? toStatus,
        string? entityType,
        Guid? entityId,
        object? data) =>
        new(caseId, eventType, summary, actorId, actorRole, fromStatus, toStatus, entityType, entityId,
            data is null ? null : JsonSerializer.Serialize(data, JsonOptions));

    // الحدث بياخد اسمه من الانتقال نفسه، عشان السجل يبقى مقروء مش كله «تغيّرت الحالة»
    private static (string Type, string Summary) DescribeStatusChange(string? from, string? to, string? reason, bool allItemsDelivered = false) =>
        to switch
        {
            "Published" => (CaseEventTypes.CasePublished,
                $"تم نشر الحالة وأصبحت متاحة للتعهد (كانت {StatusLabel(from)})."),
            "Rejected" => (CaseEventTypes.CaseRejected,
                string.IsNullOrWhiteSpace(reason)
                    ? $"تم رفض الحالة (كانت {StatusLabel(from)})."
                    : $"تم رفض الحالة (كانت {StatusLabel(from)}). السبب: {reason}"),
            "Closed" => (CaseEventTypes.CaseClosed,
                $"تم إغلاق الحالة (كانت {StatusLabel(from)})."),
            "Fulfilled" => (CaseEventTypes.CaseFulfilled,
                allItemsDelivered
                    ? $"اكتملت الحالة بتسليم كل بنودها (كانت {StatusLabel(from)})."
                    : $"اكتملت الحالة بوصول التحصيل للهدف (كانت {StatusLabel(from)})."),
            "NeedsResearch" => (CaseEventTypes.ResearchRequested,
                $"تم طلب بحث ميداني للحالة (كانت {StatusLabel(from)})."),
            _ => (CaseEventTypes.StatusChanged,
                $"تغيّرت حالة الحالة من {StatusLabel(from)} إلى {StatusLabel(to)}.")
        };

    private static string StatusLabel(string? status) => status switch
    {
        "Pending" => "قيد الانتظار",
        "NeedsResearch" => "محتاجة بحث",
        "Researched" => "تم البحث",
        "UnableToResearch" => "تعذّر البحث",
        "Published" => "منشورة",
        "Fulfilled" => "مكتملة",
        "Closed" => "مقفولة",
        "Rejected" => "مرفوضة",
        "Verified" => "مؤكد",
        "Delivered" => "تم التسليم",
        "Cancelled" => "ملغي",
        _ => status ?? "غير معروف"
    };
}
