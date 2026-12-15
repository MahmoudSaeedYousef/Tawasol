using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Moq;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Common.Uploads;
using Tawasol.Domain.Exceptions;
using Tawasol.Infrastructure.Services;
using Xunit;

namespace Tawasol.Tests.Application;

// تجريد EXIF/الموقع من الصور المرفوعة: البيانات الوصفية بتتشال من بايتات
// الصورة نفسها من غير إعادة ترميز، فبيانات الصورة بتفضل زي ما هي.
public class ImageMetadataStripperTests
{
    // مقطع JPEG: علامة + طول (شامل بايتين الطول) + محتوى
    private static byte[] Segment(byte marker, byte[] payload)
    {
        var length = payload.Length + 2;
        return new[] { (byte)0xFF, marker, (byte)(length >> 8), (byte)length }
            .Concat(payload).ToArray();
    }

    private static byte[] JpegWithExif()
    {
        var exif = Segment(0xE1, Encoding.ASCII.GetBytes("Exif\0\0GPS-LAT-LONG-SECRET"));
        var xmp = Segment(0xE1, Encoding.ASCII.GetBytes("http://ns.adobe.com/xap/1.0/\0SECRET"));
        var comment = Segment(0xFE, Encoding.ASCII.GetBytes("SECRET-COMMENT"));
        var jfif = Segment(0xE0, Encoding.ASCII.GetBytes("JFIF\0"));
        var quant = Segment(0xDB, new byte[] { 0, 1, 2, 3 });
        var sos = Segment(0xDA, new byte[] { 1, 1, 0, 0, 63, 0 });
        var scan = new byte[] { 0x11, 0xFF, 0x00, 0x22, 0xFF, 0xD9 };

        return new byte[] { 0xFF, 0xD8 }
            .Concat(jfif).Concat(exif).Concat(xmp).Concat(comment)
            .Concat(quant).Concat(sos).Concat(scan).ToArray();
    }

    private static string AsText(byte[] data) => Encoding.ASCII.GetString(data);

    [Fact]
    public void Jpeg_exif_xmp_and_comments_are_removed_but_image_data_stays()
    {
        var stripped = ImageMetadataStripper.Strip(JpegWithExif());

        Assert.DoesNotContain("SECRET", AsText(stripped));
        Assert.DoesNotContain("Exif", AsText(stripped));
        Assert.Contains("JFIF", AsText(stripped));
        // بداية ونهاية الصورة وبيانات المسح زي ما هي
        Assert.Equal(0xFF, stripped[0]);
        Assert.Equal(0xD8, stripped[1]);
        Assert.Equal(new byte[] { 0x11, 0xFF, 0x00, 0x22, 0xFF, 0xD9 }, stripped[^6..]);
    }

    [Fact]
    public void A_jpeg_without_metadata_is_unchanged()
    {
        var jpeg = new byte[] { 0xFF, 0xD8 }
            .Concat(Segment(0xE0, Encoding.ASCII.GetBytes("JFIF\0")))
            .Concat(Segment(0xDA, new byte[] { 1, 1, 0, 0, 63, 0 }))
            .Concat(new byte[] { 0x11, 0xFF, 0xD9 }).ToArray();

        Assert.Equal(jpeg, ImageMetadataStripper.Strip(jpeg));
    }

    // شريحة PNG: طول + نوع + بيانات + CRC (القيمة مش مهمة للتجريد)
    private static byte[] Chunk(string type, byte[] payload)
    {
        var length = payload.Length;
        return new[]
            {
                (byte)(length >> 24), (byte)(length >> 16), (byte)(length >> 8), (byte)length
            }
            .Concat(Encoding.ASCII.GetBytes(type))
            .Concat(payload)
            .Concat(new byte[4]).ToArray();
    }

    [Fact]
    public void Png_exif_and_text_chunks_are_removed_but_image_chunks_stay()
    {
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }
            .Concat(Chunk("IHDR", new byte[13]))
            .Concat(Chunk("eXIf", Encoding.ASCII.GetBytes("GPS-SECRET")))
            .Concat(Chunk("tEXt", Encoding.ASCII.GetBytes("Location\0SECRET")))
            .Concat(Chunk("zTXt", Encoding.ASCII.GetBytes("Comment\0SECRET")))
            .Concat(Chunk("iTXt", Encoding.ASCII.GetBytes("XML:com.adobe.xmp\0SECRET")))
            .Concat(Chunk("IDAT", new byte[] { 1, 2, 3 }))
            .Concat(Chunk("IEND", Array.Empty<byte>()))
            .Concat(Encoding.ASCII.GetBytes("TRAILING-SECRET")).ToArray();

        var stripped = ImageMetadataStripper.Strip(png);

        Assert.DoesNotContain("SECRET", AsText(stripped));
        Assert.Contains("IHDR", AsText(stripped));
        Assert.Contains("IDAT", AsText(stripped));
        Assert.EndsWith("IEND\0\0\0\0", AsText(stripped));
    }

    [Fact]
    public void A_pdf_is_returned_untouched()
    {
        var pdf = Encoding.ASCII.GetBytes("%PDF-1.7 receipt SECRET");

        Assert.Equal(pdf, ImageMetadataStripper.Strip(pdf));
    }

    [Fact]
    public void A_broken_jpeg_is_refused_instead_of_being_stored_with_its_metadata()
    {
        // APP1 بطول أكبر من الملف نفسه
        var broken = new byte[] { 0xFF, 0xD8, 0xFF, 0xE1, 0x7F, 0xFF, 0x45, 0x78 };

        Assert.Throws<DomainException>(() => ImageMetadataStripper.Strip(broken));
    }

    [Fact]
    public void A_broken_png_is_refused()
    {
        var broken = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }
            .Concat(Chunk("IHDR", new byte[13])).ToArray();

        Assert.Throws<DomainException>(() => ImageMetadataStripper.Strip(broken));
    }

    // الحفظ نفسه بيجرّد: الملف اللي على القرص هو اللي من غير EXIF،
    // في مسار البصمة (بطاقة/إيصال) ومسار الامتداد (صور عامة) على حد سواء.
    [Fact]
    public async Task Saved_images_have_no_exif_on_disk_and_pdfs_are_untouched()
    {
        var root = Path.Combine(Path.GetTempPath(), "wasel-uploads-" + Guid.NewGuid());
        try
        {
            var environment = new Mock<IWebHostEnvironment>();
            environment.SetupGet(e => e.ContentRootPath).Returns(root);
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Storage:UploadsPath"] = root
                }).Build();
            var service = new LocalFileService(
                environment.Object, configuration, Options.Create(new UploadsOptions()));

            var identity = await service.SaveSniffedFileAsync(
                new MemoryStream(JpegWithExif()), "card.jpg", "identity");
            var identityOnDisk = await File.ReadAllBytesAsync(
                Path.Combine(root, "identity", Path.GetFileName(identity.Path)));
            Assert.DoesNotContain("SECRET", AsText(identityOnDisk));
            Assert.Equal("image/jpeg", identity.ContentType);

            var casePhoto = await service.SaveFileAsync(
                new MemoryStream(JpegWithExif()), "photo.jpg", "cases");
            var caseOnDisk = await File.ReadAllBytesAsync(
                Path.Combine(root, "cases", Path.GetFileName(casePhoto)));
            Assert.DoesNotContain("SECRET", AsText(caseOnDisk));

            var pdf = Encoding.ASCII.GetBytes("%PDF-1.7 receipt");
            var receipt = await service.SaveSniffedFileAsync(
                new MemoryStream(pdf), "receipt.pdf", "receipts");
            var receiptOnDisk = await File.ReadAllBytesAsync(
                Path.Combine(root, "receipts", Path.GetFileName(receipt.Path)));
            Assert.Equal(pdf, receiptOnDisk);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }
}
