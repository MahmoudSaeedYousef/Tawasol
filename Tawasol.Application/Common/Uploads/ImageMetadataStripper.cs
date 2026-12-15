using Tawasol.Domain.Exceptions;

namespace Tawasol.Application.Common.Uploads;

// تجريد بيانات الصورة الوصفية (EXIF والموقع وXMP والنصوص) من بايتات الصورة
// نفسها، من غير إعادة ترميز: بيانات البكسلات بتفضل زي ما هي بالظبط، فمفيش
// فقد جودة ولا تغيير في الأبعاد، والصورة العامة والإيصال مايتكسروش.
// JPEG: بنشيل مقاطع APPn اللي شايلة وصف (APP1 = EXIF/XMP، APP13 = IPTC،
// وغيرها) والتعليقات COM، وبنحتفظ بـAPP0 (JFIF) وAPP2 (ICC) وAPP14 (Adobe)
// لأنها لازمة لعرض الصورة وألوانها ومفيهاش بيانات شخصية.
// PNG: بنشيل شرائح eXIf والنصوص (tEXt/iTXt/zTXt) وبنحتفظ بباقي الشرائح.
// أي محتوى تاني (PDF مثلاً) بيرجع زي ما هو من غير لمس.
// صورة بصمتها JPEG/PNG وبنيتها مكسورة بتترفض بدل ما تتخزن ببياناتها الوصفية.
public static class ImageMetadataStripper
{
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    public static byte[] Strip(byte[] data)
    {
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
            return StripJpeg(data);

        if (data.Length >= PngSignature.Length && data.AsSpan(0, PngSignature.Length).SequenceEqual(PngSignature))
            return StripPng(data);

        return data;
    }

    private static byte[] StripJpeg(byte[] data)
    {
        using var output = new MemoryStream(data.Length);
        output.Write(data, 0, 2); // SOI

        var pos = 2;
        while (true)
        {
            // كل مقطع بيبدأ بـ0xFF (وممكن حشو 0xFF زيادة) وبعده بايت العلامة
            if (pos >= data.Length || data[pos] != 0xFF)
                throw Broken();

            var markerStart = pos;
            while (pos < data.Length && data[pos] == 0xFF)
                pos++;

            if (pos >= data.Length)
                throw Broken();

            var marker = data[pos];
            pos++;

            // 0xFF00 حشو جوه بيانات مضغوطة، مش علامة مقطع في الترويسة
            if (marker == 0x00)
                throw Broken();

            // علامات من غير طول: TEM وRSTn. وEOI قبل بداية الصورة المضغوطة
            // معناه ملف مفيهوش صورة أصلاً.
            if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7))
            {
                output.Write(data, markerStart, pos - markerStart);
                continue;
            }

            if (marker == 0xD9)
                throw Broken();

            if (pos + 2 > data.Length)
                throw Broken();

            var segmentLength = (data[pos] << 8) | data[pos + 1];
            if (segmentLength < 2 || pos + segmentLength > data.Length)
                throw Broken();

            var segmentEnd = pos + segmentLength;

            // SOS: من هنا البيانات المضغوطة لآخر الملف بتتنسخ زي ما هي
            if (marker == 0xDA)
            {
                output.Write(data, markerStart, data.Length - markerStart);
                return output.ToArray();
            }

            if (!IsDescriptiveSegment(marker))
                output.Write(data, markerStart, segmentEnd - markerStart);

            pos = segmentEnd;
        }
    }

    // APP0 وAPP2 وAPP14 بس اللي بيعدّوا من مقاطع APPn؛ الباقي وصف بيتمسح،
    // ومعاه التعليقات الحرة COM اللي ممكن تشيل أي نص.
    private static bool IsDescriptiveSegment(byte marker) =>
        marker == 0xFE // COM
        || (marker >= 0xE0 && marker <= 0xEF
            && marker != 0xE0 // APP0 JFIF
            && marker != 0xE2 // APP2 ICC
            && marker != 0xEE); // APP14 Adobe

    private static byte[] StripPng(byte[] data)
    {
        using var output = new MemoryStream(data.Length);
        output.Write(data, 0, PngSignature.Length);

        var pos = PngSignature.Length;
        var firstChunk = true;

        while (true)
        {
            // كل شريحة: طول (4) + نوع (4) + بيانات + CRC (4)
            if (pos + 8 > data.Length)
                throw Broken();

            var length = (long)((uint)data[pos] << 24 | (uint)data[pos + 1] << 16
                                | (uint)data[pos + 2] << 8 | data[pos + 3]);
            var type = System.Text.Encoding.ASCII.GetString(data, pos + 4, 4);
            var chunkEnd = pos + 8 + length + 4;

            if (length < 0 || chunkEnd > data.Length)
                throw Broken();

            if (firstChunk && type != "IHDR")
                throw Broken();

            firstChunk = false;

            if (type is not ("eXIf" or "tEXt" or "iTXt" or "zTXt"))
                output.Write(data, pos, (int)(chunkEnd - pos));

            pos = (int)chunkEnd;

            // IEND آخر شريحة: أي بايتات بعدها مش جزء من الصورة وبتتشال
            if (type == "IEND")
                return output.ToArray();
        }
    }

    // نفس رسالة عدم تطابق المحتوى، فبتترجم لعربي في UploadErrors زي الباقي
    private static DomainException Broken() =>
        new("File content does not match its extension.");
}
