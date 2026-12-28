using Tawasol.Domain.Entities;

namespace Tawasol.Domain.ValueObjects;

// سطر بلاغ في قايمة الحكيم: البلاغ نفسه، ومعاه تنبيه التكرار
// المحتمل لو نفس رقم التواصل ظهر في بلاغ أقدم (حتى لو البلاغ
// الأقدم حالته مختلفة ومش ظاهر في الفلتر الحالي).
public record CaseReportRow(CaseReport Report, bool IsPossibleDuplicate);
