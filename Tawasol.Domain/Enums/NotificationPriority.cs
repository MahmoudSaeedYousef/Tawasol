namespace Tawasol.Domain.Enums;

// أولوية الإشعار عند محرك القرار: الحرجة بس اللي بتكسر سقف الإزعاج
// وساعات الهدوء، والضوضاء ما بتتحولش لإشعار أصلًا.
public enum NotificationPriority
{
    Noise = 0,
    Social = 1,
    Operational = 2,
    Personal = 3,
    Critical = 4
}
