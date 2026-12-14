using Tawasol.Domain.Exceptions;
using Tawasol.Domain.Interfaces.Repositories;
using Tawasol.Domain.ValueObjects;

namespace Tawasol.Application.Common.Donations;

// توليد الكود المرجعي لتبرع مسجل: نفس قاعدة تبرع الضيف بالظبط — كود عشوائي
// من نفس الأبجدية، وفحص فرادة قبل الحفظ، وإعادة توليد لو اتكرر.
//
// الفحص هنا استباقي بس؛ الحقيقة النهائية هي الفهرس الفريد على العمود، فأي
// تصادم بيفشل عند الحفظ بدل ما يتخزن مرتين.
public static class DonationReferenceCodeFactory
{
    private const int Attempts = 5;

    public static async Task<string> NextAsync(
        IDonationRepository donationRepository, CancellationToken ct = default)
    {
        for (var i = 0; i < Attempts; i++)
        {
            var code = GuestReferenceCode.Generate();

            if (!await donationRepository.ReferenceCodeExistsAsync(code, ct))
                return code;
        }

        throw new DomainException("مقدرناش نولّد كود مرجعي فريد للتبرع. جرب تاني.");
    }

    // نفس التوليد للتعهد العيني، بس الفرادة بتتفحص في الجدولين: الكود واحد
    // للنوعين، فلو اتكرر بين تبرع مالي وتعهد عيني، «تابع تبرعك» هيلاقي واحد
    // بس منهم ويسيب التاني.
    public static async Task<string> NextInKindAsync(
        IDonationRepository donationRepository,
        IInKindDonationRepository inKindDonationRepository,
        CancellationToken ct = default)
    {
        for (var i = 0; i < Attempts; i++)
        {
            var code = GuestReferenceCode.Generate();

            if (await donationRepository.ReferenceCodeExistsAsync(code, ct))
                continue;

            if (await inKindDonationRepository.ReferenceCodeExistsAsync(code, ct))
                continue;

            return code;
        }

        throw new DomainException("مقدرناش نولّد كود مرجعي فريد للتعهد. جرب تاني.");
    }
}
