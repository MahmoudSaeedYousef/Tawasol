using Tawasol.Application.Features.Cases.Commands.AddCaseAttachments;

namespace Tawasol.Application.Common.Donations;

// ملفات طلب الدفع المسجل (على حالة أو صندوق عام): الموبايل الحالي
// بيبعت صورة إيصال التحويل في حقل proofImage وPDF الإيصال في receipt،
// والويب بيبعت الإيصال في receipt. فغياب receipt مع وجود proofImage
// معناه إن proofImage هو الإيصال نفسه، مش صورة إثبات منفصلة —
// بيتحفظ كإيصال مرة واحدة ومش بيتحفظ كمان كإثبات.
// ولو receipt موجود فعلاً، proofImage بيفضل صورة إثبات منفصلة زي ما هو.
public static class RegisteredDonationFiles
{
    public static (FileModel? ProofImage, FileModel? Receipt) Resolve(
        FileModel? proofImage, FileModel? receipt) =>
        receipt is not null
            ? (proofImage, receipt)
            : (null, proofImage);
}
