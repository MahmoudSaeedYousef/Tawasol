using Tawasol.Application.Common.Uploads;
using Tawasol.Domain.Exceptions;
using Xunit;

namespace Tawasol.Tests.Application;

// رسايل الرفع اللي بتوصل للمستخدم لازم تبقى عربي
public class UploadErrorsTests
{
    [Fact]
    public void A_disallowed_extension_becomes_an_arabic_message()
    {
        var message = UploadErrors.ToArabic(new DomainException("Invalid file extension: .docx"));

        Assert.Equal(UploadErrors.UnsupportedFile, message);
    }

    [Fact]
    public void A_file_whose_content_does_not_match_becomes_an_arabic_message()
    {
        var message = UploadErrors.ToArabic(new DomainException("File content does not match its extension."));

        Assert.Equal(UploadErrors.BrokenFile, message);
    }

    [Fact]
    public void An_arabic_size_message_is_kept_as_it_is()
    {
        const string tooLarge = "أقصى حجم للملف 5 ميجا.";

        Assert.Equal(tooLarge, UploadErrors.ToArabic(new DomainException(tooLarge)));
    }

    [Fact]
    public void An_arabic_business_message_is_kept_as_it_is()
    {
        const string notOwner = "التبرع ده مش بتاعك.";

        Assert.Equal(notOwner, UploadErrors.ToArabic(new DomainException(notOwner)));
    }
}
