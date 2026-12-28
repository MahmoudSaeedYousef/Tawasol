using System.Linq;
using MediatR;
using Tawasol.Application.Common.Models;
using Tawasol.Application.DTOs.Settings;
using Tawasol.Domain.Entities;
using Tawasol.Application.Interfaces.Services;
using Tawasol.Domain.Interfaces.Repositories;

namespace Tawasol.Application.Features.Admin.Commands.SaveTransferMethod;

public class SaveTransferMethodCommandHandler(
    ITransferMethodRepository repository,
    ICaseUpdateService caseUpdateService)
    : IRequestHandler<SaveTransferMethodCommand, Result<TransferMethodDto>>
{
    public async Task<Result<TransferMethodDto>> Handle(SaveTransferMethodCommand request, CancellationToken ct)
    {
        var kind = (request.Kind ?? string.Empty).Trim();
        if (!TransferMethodKinds.IsKnown(kind))
        {
            return Result<TransferMethodDto>.Failure(
                "نوع طريقة التحويل مش معروف. المسموح: VodafoneCash أو InstaPay أو Wallet.",
                "تحقق من البيانات");
        }

        // الرقم بيتعرض للمتبرع زي ما هو. فودافون كاش والمحفظة أرقام بس
        // (ومعاها + أو - أو مسافة) زي ما كانوا، وإنستاباي كمان بيقبل
        // يوزرنيم/IPA بحروف و@ و. و- و_، أو رقم موبايل زي ما هو.
        var number = (request.Number ?? string.Empty).Trim();
        if (!IsValidNumber(kind, number))
        {
            return Result<TransferMethodDto>.Failure(
                kind == TransferMethodKinds.InstaPay
                    ? "معرّف إنستاباي لازم يكون يوزرنيم/IPA بحروف وأرقام و@ و. و- و_، أو رقم موبايل، من 3 لـ64 خانة."
                    : "رقم التحويل لازم يكون أرقام بس (وممكن + أو - أو مسافة)، من 6 لـ32 خانة.",
                "تحقق من البيانات");
        }

        var noteInstruction = string.IsNullOrWhiteSpace(request.NoteInstruction)
            ? null
            : request.NoteInstruction.Trim();
        if (noteInstruction is { Length: > 120 })
        {
            return Result<TransferMethodDto>.Failure(
                "كلمة الملاحظة لازم تكون 120 خانة أو أقل.",
                "تحقق من البيانات");
        }

        // رابط الدفع اختياري لأي طريقة، ولو اتكتب لازم يكون رابط
        // إنستاباي الرسمي نفسه: https ونطاقه ipn.eg بالظبط (مش
        // subdomain ولا http ولا أي نطاق تاني)، عشان زرار «افتح
        // InstaPay وحوّل» ما يودّيش المتبرع لمكان غلط. الفاضي = مفيش رابط.
        var paymentLink = string.IsNullOrWhiteSpace(request.PaymentLink)
            ? null
            : request.PaymentLink.Trim();
        if (paymentLink is not null && !IsValidPaymentLink(paymentLink))
        {
            return Result<TransferMethodDto>.Failure(
                "رابط الدفع لازم يكون رابط إنستاباي رسمي بيبدأ بـ https://ipn.eg/ أو يفضل فاضي.",
                "تحقق من البيانات");
        }

        TransferMethod method;
        TransferMethodState? before = null;
        string action;

        if (request.Id is { } id && id != Guid.Empty)
        {
            var existing = await repository.GetByIdAsync(id, ct);
            if (existing is null)
            {
                return Result<TransferMethodDto>.Failure(
                    "طريقة التحويل مش موجودة.",
                    "مش موجود");
            }

            // لقطة قبل التعديل، عشان السجل يقول إيه اللي اتغيّر بالظبط
            before = TransferMethodState.Capture(existing);
            action = TransferMethodChangeActions.Updated;
            existing.Update(kind, number, request.RecipientName, request.DisplayOrder, request.ActorId, noteInstruction, paymentLink);
            method = existing;
        }
        else
        {
            action = TransferMethodChangeActions.Created;
            method = new TransferMethod(kind, number, request.RecipientName, request.DisplayOrder, request.ActorId, noteInstruction, paymentLink);
            await repository.AddAsync(method, ct);
        }

        // سجل التغيير في نفس الحفظ: مفيش تعديل في أرقام التحويل من غير أثر
        await repository.AddChangeLogAsync(
            new TransferMethodChangeLog(method, action, request.ActorId, before), ct);

        await repository.SaveChangesAsync(ct);
        await caseUpdateService.NotifyAppSettingChangedAsync("transferMethods");

        var dto = new TransferMethodDto(
            method.Id, method.Kind, method.Number, method.RecipientName, method.DisplayOrder, method.IsEnabled,
            method.NoteInstruction, method.PaymentLink);

        return Result<TransferMethodDto>.Success(dto, "تم حفظ طريقة التحويل");
    }

    // رابط الدفع: مطلق، https بس، والنطاق ipn.eg بالحرف من غير
    // subdomain ولا بيانات دخول ولا بورت غريب ولا مسافات جواه.
    private static bool IsValidPaymentLink(string paymentLink)
    {
        if (paymentLink.Length > 512
            || paymentLink.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            return false;

        return Uri.TryCreate(paymentLink, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && string.Equals(uri.Host, "ipn.eg", StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrEmpty(uri.UserInfo)
            && uri.IsDefaultPort;
    }

    // التحقق حسب النوع: الطرق الرقمية زي ما هي بالحرف، وإنستاباي أوسع
    // عشان اليوزرنيم/IPA. اليوزرنيم مفيهوش مسافات ولا +، و@ واحدة بس
    // وبطرفين مش فاضيين، ومبيبدأش ولا ينتهي بـ. أو - أو @.
    private static bool IsValidNumber(string kind, string number)
    {
        if (kind != TransferMethodKinds.InstaPay)
        {
            return number.Length is >= 6 and <= 32
                && number.All(c => char.IsDigit(c) || c is '+' or '-' or ' ');
        }

        if (number.Length is < 3 or > 64)
            return false;

        // رقم موبايل لإنستاباي: نفس قاعدة الطرق الرقمية
        if (number.All(c => char.IsDigit(c) || c is '+' or '-' or ' '))
            return number.Count(char.IsDigit) >= 6;

        if (number.Any(c => !char.IsLetterOrDigit(c) && c is not ('@' or '.' or '-' or '_')))
            return false;

        if (number[0] is '.' or '-' or '@' || number[^1] is '.' or '-' or '@')
            return false;

        var atParts = number.Split('@');
        if (atParts.Length > 2)
            return false;

        // IPA: يوزرنيم@جهة، والجهة حروف/أرقام (ونقطة/شرطة جواها) من خانتين
        if (atParts.Length == 2
            && (atParts[0].Length == 0
                || atParts[1].Length < 2
                || atParts[1].Any(c => !char.IsLetterOrDigit(c) && c is not ('.' or '-'))))
            return false;

        return number.Any(char.IsLetter);
    }
}
