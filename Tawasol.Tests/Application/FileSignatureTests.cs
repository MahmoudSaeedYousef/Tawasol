using System.Text;
using Tawasol.Application.Common.Uploads;
using Tawasol.Domain.Exceptions;
using Xunit;

namespace Tawasol.Tests.Application;

// نوع الملف من محتواه مش من اسمه: الموبايل بيضغط الصورة لـJPEG وساعات بيسيب
// الاسم .png، وكمان بيبعت النوع application/octet-stream.
public class FileSignatureTests
{
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00];
    private static readonly byte[] JpegHeader = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46];
    private static readonly byte[] PdfHeader = [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37];

    [Fact]
    public void A_png_is_detected_from_its_bytes()
    {
        var detected = FileSignature.Detect(PngHeader);

        Assert.NotNull(detected);
        Assert.Equal(".png", detected!.Value.Extension);
        Assert.Equal("image/png", detected.Value.ContentType);
    }

    [Fact]
    public void A_jpeg_is_detected_from_its_bytes()
    {
        var detected = FileSignature.Detect(JpegHeader);

        Assert.NotNull(detected);
        Assert.Equal(".jpg", detected!.Value.Extension);
        Assert.Equal("image/jpeg", detected.Value.ContentType);
    }

    [Fact]
    public void A_pdf_is_detected_from_its_bytes()
    {
        var detected = FileSignature.Detect(PdfHeader);

        Assert.NotNull(detected);
        Assert.Equal(".pdf", detected!.Value.Extension);
        Assert.Equal("application/pdf", detected.Value.ContentType);
    }

    [Fact]
    public void Jpeg_content_named_png_is_saved_as_jpeg()
    {
        // دي بالظبط الحالة اللي كسرت رفع الإيصال: صورة مضغوطة JPEG باسم 8393.png
        var detected = FileSignature.Detect(JpegHeader);

        Assert.Equal(".jpg", detected!.Value.Extension);
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07 })]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 0x00, 0x00, 0x00, 0x00 })] // RIFF (مش صورة مدعومة)
    public void Unknown_content_has_no_type(byte[] head)
    {
        Assert.Null(FileSignature.Detect(head));
    }

    [Fact]
    public async Task Detecting_from_a_stream_leaves_it_at_the_start()
    {
        await using var stream = new MemoryStream([.. JpegHeader, 0x11, 0x22, 0x33]);

        var detected = await FileSignature.DetectAsync(stream);

        Assert.Equal(".jpg", detected!.Value.Extension);
        Assert.Equal(0, stream.Position);
    }

    [Fact]
    public void An_unknown_file_gets_a_clear_arabic_message()
    {
        var message = UploadErrors.ToArabic(new DomainException("Unsupported file content"));

        Assert.Equal(UploadErrors.UnknownContent, message);
        Assert.Contains("مش صورة", message);
    }
}
