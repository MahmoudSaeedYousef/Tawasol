using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Settings;

namespace Tawasol.Application.Features.Admin.Commands.UpdateAppSetting;

// تعديل قيمة إعداد موجود. المفاتيح بتيجي من الكود، فمفيش إنشاء مفتاح جديد من
// اللوحة: المفتاح اللي مش معروف بيرجع «مش موجود».
public record UpdateAppSettingCommand(
    string Key,
    string Value,
    string? DisplayValue,
    Guid ActorId) : IRequest<Result<AppSettingDto>>;
