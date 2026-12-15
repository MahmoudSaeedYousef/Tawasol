namespace Tawasol.Application.Features.Notifications.ReviewQueue;

/// <summary>
/// تغطية أحداث طوابير المراجعة للحكيم والباحث، مجمّعة لا فردية:
/// إشعار محفوظ عددي واحد لكل طابور بيتحدّث فورًا (فالبادج بيتحرك على
/// طول)، وpush خارجي مجمّع واحد لما الطابور يوصل حد أو يعدّي وقت،
/// بصيغة عددية ومن غير أسماء أو مبالغ. اللي حكيم وباحث معًا بيوصله
/// واحد مدمج بس بالأولوية الأعلى (الحكيم)، وسقف العشرة للخارجي بس
/// والصامت برّه الحساب. التنفيذ ما بيرميش أبدًا: فشل الإشعار ما يوقعش
/// العملية الأصلية اللي خلصت واتحفظت خلاص.
/// </summary>
public interface IReviewQueueNotifier
{
    /// <summary>طابور الحكيم: تبرع/تعهد/حالة/هوية بانتظار المراجعة وتقرير ميداني.</summary>
    Task RefreshHakimQueueAsync(CancellationToken ct = default);

    /// <summary>طابور الباحث: طلبات بحث مستنية.</summary>
    Task RefreshResearcherQueueAsync(CancellationToken ct = default);

    /// <summary>الطابورين معًا: للجوب الدوري اللي بيوصّل المستحق بعد الوقت أو الهدوء.</summary>
    Task RefreshAllQueuesAsync(CancellationToken ct = default);
}
