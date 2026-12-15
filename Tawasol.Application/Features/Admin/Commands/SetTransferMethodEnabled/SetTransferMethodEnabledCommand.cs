using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Settings;

namespace Tawasol.Application.Features.Admin.Commands.SetTransferMethodEnabled;

// تشغيل/إيقاف طريقة تحويل من غير حذف الصف، عشان الرجوع عنها يبقى بضغطة.
public record SetTransferMethodEnabledCommand(
    Guid Id,
    bool IsEnabled,
    Guid? ActorId) : IRequest<Result<TransferMethodDto>>;
