namespace Tawasol.Application.Common.Uploads;

// نوع الملف من محتواه نفسه (بصمة أول بايتات)، مش من اسمه ولا من الـContent-Type
// اللي العميل بيبعته. الموبايل بيضغط الصور فبتطلع JPEG وساعات بيسيب الاسم .png،
// وكمان بيبعت النوع application/octet-stream، فالبصمة هي الحكم.
public static class FileSignature
{
    private const int HeaderLength = 8;

    // بيرجع الامتداد الصح ونوع المحتوى، أو null لو مش نوع مدعوم
    public static (string Extension, string ContentType)? Detect(ReadOnlySpan<byte> head)
    {
        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (head.Length >= 8
            && head[0] == 0x89 && head[1] == 0x50 && head[2] == 0x4E && head[3] == 0x47
            && head[4] == 0x0D && head[5] == 0x0A && head[6] == 0x1A && head[7] == 0x0A)
            return (".png", "image/png");

        // JPEG: FF D8 FF
        if (head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF)
            return (".jpg", "image/jpeg");

        // PDF: %PDF
        if (head.Length >= 4 && head[0] == 0x25 && head[1] == 0x50 && head[2] == 0x44 && head[3] == 0x46)
            return (".pdf", "application/pdf");

        return null;
    }

    // بيقرا أول البايتات من الستريم ويرجّع مكانه زي ما كان لو قابل للتنقل
    public static async Task<(string Extension, string ContentType)?> DetectAsync(
        Stream stream,
        CancellationToken ct = default)
    {
        var header = new byte[HeaderLength];
        var total = 0;

        while (total < HeaderLength)
        {
            var read = await stream.ReadAsync(header.AsMemory(total, HeaderLength - total), ct);
            if (read == 0) break;

            total += read;
        }

        if (stream.CanSeek) stream.Position = 0;

        return Detect(header.AsSpan(0, total));
    }
}
