namespace Tawasol.Application.Features.Notifications.ReviewQueue;

/// <summary>
/// ذاكرة الـpush المجمّع: آخر تنبيه خارجي لكل مستخدم وطابور، وعدد
/// التنبيهات الخارجية في اليوم. الصامت (محفوظ وبادج وSignalR) ما
/// بيتسجلش هنا أصلًا، فمش بيستهلك من سقف العشرة.
/// في الذاكرة عن قصد في المرحلة دي (مفيش جدول ولا ميجريشن): إعادة تشغيل
/// السيرفر ممكن تسمح بتنبيه مجمّع واحد زيادة، والمحفوظ والبادج مش بيتأثروا.
/// الحالة الدائمة (outbox وحالة إرسال) جزء من محرك القرار في مجموعة 1.
/// </summary>
public sealed class ReviewQueuePushState
{
    private readonly object _gate = new();
    private readonly Dictionary<(Guid UserId, string Queue), (DateTime LastPushAtUtc, int LastTotal)> _lastPush = new();
    private readonly Dictionary<(Guid UserId, DateOnly Day), int> _pushesPerDay = new();

    public (DateTime? LastPushAtUtc, int LastTotal, int PushesToday) Read(
        Guid userId, string queue, DateTime nowUtc)
    {
        lock (_gate)
        {
            DateTime? lastPushAt = null;
            var lastTotal = 0;
            if (_lastPush.TryGetValue((userId, queue), out var value))
            {
                lastPushAt = value.LastPushAtUtc;
                lastTotal = value.LastTotal;
            }

            var today = _pushesPerDay.TryGetValue(
                (userId, ReviewQueuePushPolicy.CairoDay(nowUtc)), out var count) ? count : 0;
            return (lastPushAt, lastTotal, today);
        }
    }

    public void RecordPush(Guid userId, string queue, int total, DateTime nowUtc)
    {
        lock (_gate)
        {
            _lastPush[(userId, queue)] = (nowUtc, total);

            var day = ReviewQueuePushPolicy.CairoDay(nowUtc);
            // تنضيف أيام قديمة عشان الذاكرة ما تكبرش مع الوقت
            foreach (var key in _pushesPerDay.Keys.Where(k => k.Day < day).ToList())
                _pushesPerDay.Remove(key);

            var keyToday = (userId, day);
            _pushesPerDay[keyToday] = _pushesPerDay.TryGetValue(keyToday, out var count)
                ? count + 1
                : 1;
        }
    }
}
