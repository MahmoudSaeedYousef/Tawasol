using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Feedback;

namespace Tawasol.Application.Features.Feedback.Admin;

// قائمة رسائل «شكوى أو اقتراح» عند الحكيم بس (رسائل حساسة، ما
// بتتنشرش): الأحدث الأول، وفلترة اختيارية بالحالة و/أو النوع
// بقيم العقد (New/Seen/Done وDonationProblem/CaseNote/...).
// IsHakim بييجي من التوكن في الـendpoint، والـhandler بيتحقق
// منه كمان زي باقي إعدادات الحكيم، فالصلاحية مش معتمدة على
// طبقة واحدة.
public record GetAdminFeedbackQuery(string? Status, string? Type, bool IsHakim)
    : IRequest<Result<List<FeedbackMessageDto>>>;

// تغيير حالة رسالة (جديد / اتشاف / خلص) عند الحكيم بس
public record UpdateFeedbackStatusCommand(
    Guid Id, string? Status, Guid ActorId, bool IsHakim)
    : IRequest<Result<FeedbackMessageDto>>;

// عدّاد الرسائل الجديدة جوه التطبيق عند الحكيم، من غير إشعار فوري
public record GetFeedbackNewCountQuery(bool IsHakim)
    : IRequest<Result<int>>;
