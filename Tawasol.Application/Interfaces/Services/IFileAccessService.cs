using System;
using System.Threading;
using System.Threading.Tasks;

namespace Tawasol.Application.Interfaces.Services
{
    // فحص صلاحية قراءة ملف محفوظ: كل ملف بيتربط بصاحبه من الداتابيز قبل ما يتقدّم
    public interface IFileAccessService
    {
        Task<bool> CanReadAsync(string path, Guid? userId, string? role, CancellationToken ct = default);
    }
}
