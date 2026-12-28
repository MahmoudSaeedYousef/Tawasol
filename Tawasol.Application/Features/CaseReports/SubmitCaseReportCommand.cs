using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.CaseReports;

namespace Tawasol.Application.Features.CaseReports;

// بلاغ «بلّغ عن حالة» من زائر أو مستخدم عادي (قرار محمود
// 2026-12-28): خطوة واحدة من غير حساب ولا صور ولا مستندات،
// وموافقة الأسرة على التواصل إلزامية. IpHash هاش عنوان الشبكة
// من الـendpoint (العنوان الخام عمره ما بيوصل هنا ولا بيتخزن).
// الرد تأكيد استلام بس: البلاغ مش حالة، مفيش كود متابعة، ومفيش
// إشعار فوري ولا تعيين باحث ولا تحويل تلقائي لحالة.
public record SubmitCaseReportCommand(
    string? FamilyName,
    string? ContactPhone,
    string? Area,
    string? NeedSummary,
    bool FamilyConsent,
    string? IpHash) : IRequest<Result<SubmitCaseReportResponseDto>>;
