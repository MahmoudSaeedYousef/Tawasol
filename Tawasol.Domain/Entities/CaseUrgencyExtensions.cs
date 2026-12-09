namespace Tawasol.Domain.Entities;

/// <summary>
/// استعجال الحالة، مكتوبة extension methods عشان كيان <see cref="Case"/> نفسه
/// يفضل زي ما هو من غير أي تعديل عليه.
/// النطاق نفسه اللي فلتر isUrgent بيقراه في CaseRepository.GetCasesPagedAsync:
/// الأولوية 1-4 مستعجلة (1 أعلى)، و0 أو null عادية.
/// </summary>
public static class CaseUrgencyExtensions
{
    /// <summary>الحالة مستعجلة ولا لأ.</summary>
    public static bool IsUrgent(this Case @case) => @case.Priority is > 0 and < 5;

    /// <summary>
    /// تحويل الحالة لمستعجلة أو رجوعها عادية.
    /// لو كانت مستعجلة أصلاً بدرجة معينة (1-4) بنسيب درجتها زي ما هي،
    /// ولو اتشالت بترجع 0.
    /// </summary>
    public static void SetUrgency(this Case @case, bool isUrgent)
    {
        if (isUrgent)
        {
            if (!@case.IsUrgent()) @case.Priority = 1;
            return;
        }

        @case.Priority = 0;
    }
}
