using MediatR;
using Tawasol.Application.Common.Models;

namespace Tawasol.Application.Features.Users.Commands.UpdatePreferredLanguage;

// لغة الواجهة المحفوظة على الحساب: الموبايل بيزامنها عند تغيير اللغة
// في الإعدادات وعند الدخول، ونصوص الإشعارات بتتكتب بيها. القيمة
// بتتطبيع في الكيان لـ ar أو en، والرد هو اللغة المحفوظة فعلًا.
public record UpdatePreferredLanguageCommand(Guid UserId, string? Language)
    : IRequest<Result<string>>;
