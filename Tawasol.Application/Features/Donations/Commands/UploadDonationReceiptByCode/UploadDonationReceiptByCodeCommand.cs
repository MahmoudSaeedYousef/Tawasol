using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;

namespace Tawasol.Application.Features.Donations.Commands.UploadDonationReceiptByCode;

// رفع إيصال التحويل بكود التبرع بدل التوكن: الضيف معندوش حساب، والكود هو
// المفتاح الوحيد اللي معاه. الملف بييجي multipart بنفس شكل رفع الإيصال
// بالتوكن، عشان كود الموبايل يفضل مسار واحد للاتنين.
public record UploadDonationReceiptByCodeCommand(string? Code, FileModel File)
    : IRequest<Result<string>>;
