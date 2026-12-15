using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Notifications.HomeBanner;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Entities;
using Tawasol.Domain.Enums;
using Tawasol.Domain.Interfaces;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Notifications.Commands.SyncHomeBannerState;

// مزامنة حالة بانر الرئيسية من جهاز لحساب صاحبه. الرد هو لقطة
// الحساب بعد الدمج، فالجهاز اللي بعت بيتصلح على طول لو قرار
// جهاز تاني كسب، والأجهزة التانية المفتوحة بيجيلها إشارة SignalR
// تعيد الجلب. الحساب من التوكن بس: مفيش userId في الجسم، فحساب
// ما يقدرش يكتب حالة حساب تاني ولا يرثها.
public class SyncHomeBannerStateCommandHandler(
    IHomeBannerStateRepository repository,
    IUnitOfWork unitOfWork,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<SyncHomeBannerStateCommand, Result<HomeBannerStateSnapshotDto>>
{
    public async Task<Result<HomeBannerStateSnapshotDto>> Handle(
        SyncHomeBannerStateCommand request, CancellationToken ct)
    {
        if (request.Entries.Count > HomeBannerStateMapping.MaxEntriesPerSync)
            return Result<HomeBannerStateSnapshotDto>.Failure(
                "دفعة المزامنة أكبر من الحد المسموح.");

        var now = DateTime.UtcNow;
        var states = await repository.GetByUserIdAsync(request.UserId, ct);
        var byKey = states.ToDictionary(s => s.EventKey, StringComparer.Ordinal);
        var changed = false;

        // شيل «اتشاف» قبل باقي الأفعال: تأجيل طلب المراجعة بيتبعت
        // cleared + snoozed لنفس المفتاح، والتأجيل هو القرار الأخير.
        foreach (var entry in Ordered(request.Entries))
        {
            if (!HomeBannerStateMapping.IsValidEventKey(entry.EventKey)) continue;
            if (!HomeBannerStateMapping.TryParseKind(entry.Kind, out var kind)) continue;
            var key = entry.EventKey.Trim();
            var updatedAt = HomeBannerStateMapping.ClampUpdatedAt(entry.UpdatedAtUtc, now);
            var snoozedUntil = entry.SnoozedUntilUtc.HasValue
                ? HomeBannerStateMapping.ClampUpdatedAt(entry.SnoozedUntilUtc.Value, now.AddDays(30))
                : (DateTime?)null;
            // قص التأجيل: لا في الماضي البعيد ولا بعد شهر من دلوقتي.
            if (snoozedUntil.HasValue && snoozedUntil.Value > now.AddDays(30))
                snoozedUntil = now.AddDays(30);

            if (!byKey.TryGetValue(key, out var existing))
            {
                // تأجيل خلص وقته قبل ما يوصل ما يفتحش صف من أصله.
                if (kind == HomeBannerStateKind.Snoozed
                    && (!snoozedUntil.HasValue || snoozedUntil.Value <= now))
                    continue;
                var created = new HomeBannerState(
                    request.UserId, key, kind, snoozedUntil, updatedAt);
                await repository.AddAsync(created, ct);
                byKey[key] = created;
                states.Add(created);
                changed = true;
                continue;
            }

            // رفع الحالة المحلية القديمة أول مرة بيملأ الفراغات بس:
            // أي قرار موجود على الحساب من جهاز تاني أحدث منه بالتعريف.
            if (request.Migration) continue;

            if (existing.TryApply(kind, snoozedUntil, updatedAt, now))
                changed = true;
        }

        changed |= Prune(states, now);

        if (changed)
        {
            await unitOfWork.SaveChangesAsync(ct);
            // أجهزة نفس الحساب المفتوحة تعيد الجلب فورًا بدل ما
            // تستنى رجوعها للمقدمة. الإشارة معرّف بس، من غير محتوى.
            try
            {
                await caseUpdateService.NotifyHomeBannerStateChangedAsync(request.UserId);
            }
            catch
            {
                // الحالة اتحفظت، والجهاز التاني هيلاقيها عند أول جلب.
            }
        }

        return Result<HomeBannerStateSnapshotDto>.Success(
            HomeBannerStateMapping.Snapshot(states));
    }

    private static IEnumerable<HomeBannerStateEntryDto> Ordered(
        List<HomeBannerStateEntryDto> entries) =>
        entries.OrderBy(e => string.Equals(
            e.Kind, "cleared", StringComparison.OrdinalIgnoreCase) ? 0 : 1);

    // تقليم فوق السقف: شواهد القبر والتأجيلات المنتهية الأول،
    // وبعدين أقدم «اتشاف»، والإغلاق ما يتلمسش إلا لو مفيش غيره.
    private bool Prune(List<HomeBannerState> states, DateTime now)
    {
        var excess = states.Count - HomeBannerStateMapping.MaxStatesPerUser;
        if (excess <= 0) return false;

        var victims = states
            .OrderBy(s => s.Kind switch
            {
                HomeBannerStateKind.Cleared => 0,
                HomeBannerStateKind.Snoozed when !s.IsActiveSnooze(now) => 1,
                HomeBannerStateKind.Seen => 2,
                HomeBannerStateKind.Snoozed => 3,
                _ => 4
            })
            .ThenBy(s => s.UpdatedAtUtc)
            .Take(excess)
            .ToList();

        foreach (var victim in victims)
        {
            repository.Remove(victim);
            states.Remove(victim);
        }
        return victims.Count > 0;
    }
}
