using System.Buffers.Binary;
using System.IO.Compression;

namespace Tawasol.Application.Common.Sharing;

// صورة المشاركة اللي بتظهر في معاينة واتساب وفيسبوك.
// الحالة اللي ليها صورة افتراضية بتتقدم صورتها نفسها من مسار عام، والحالة اللي
// مفيهاش صورة بتاخد الصورة دي: صورة بسيطة بلون البراند بتتولد من الكود،
// من غير أي مكتبة رسم ولا ملف ستاتيك.
public static class CaseShareImage
{
    public const int Width = 1200;
    public const int Height = 630;

    // خلفية كحلي زي الصفحة، وشريط تقدم رمادي وفوقه جزء سماوي — من غير أي نص،
    // عشان مفيش محرك خطوط في المشروع.
    private static readonly (byte R, byte G, byte B) Background = (0x0B, 0x15, 0x26);
    private static readonly (byte R, byte G, byte B) Track = (0x1E, 0x29, 0x3B);
    private static readonly (byte R, byte G, byte B) Fill = (0x22, 0xD3, 0xEE);

    private static readonly Lazy<byte[]> BrandImage = new(BuildBrandPng, isThreadSafe: true);

    // الصورة الافتراضية (بتتبني مرة واحدة وبتتخزن في الذاكرة، حجمها كام كيلو)
    public static byte[] BrandPng() => BrandImage.Value;

    // أبعاد الصورة من أول بايتات الملف: PNG وJPEG وGIF. بترجع null لو مش معروف،
    // وساعتها الصفحة بتستخدم أبعاد الصورة الافتراضية.
    public static (int Width, int Height)? TryReadDimensions(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 24 && head[0] == 0x89 && head[1] == 0x50 && head[2] == 0x4E && head[3] == 0x47)
        {
            // PNG: العرض والطول في أول chunk بعد التوقيع (IHDR)
            var width = (int)BinaryPrimitives.ReadUInt32BigEndian(head.Slice(16, 4));
            var height = (int)BinaryPrimitives.ReadUInt32BigEndian(head.Slice(20, 4));

            return width > 0 && height > 0 ? (width, height) : null;
        }

        if (head.Length >= 10 && head[0] == (byte)'G' && head[1] == (byte)'I' && head[2] == (byte)'F')
            return (BinaryPrimitives.ReadUInt16LittleEndian(head.Slice(6, 2)),
                    BinaryPrimitives.ReadUInt16LittleEndian(head.Slice(8, 2)));

        if (head.Length >= 4 && head[0] == 0xFF && head[1] == 0xD8)
            return ReadJpegDimensions(head);

        return null;
    }

    // JPEG: بنمشي على المقاطع لحد مقطع بداية الإطار (SOFn) اللي فيه الطول والعرض
    private static (int Width, int Height)? ReadJpegDimensions(ReadOnlySpan<byte> head)
    {
        var index = 2;

        while (index + 9 < head.Length)
        {
            if (head[index] != 0xFF)
            {
                index++;
                continue;
            }

            var marker = head[index + 1];

            // المقاطع اللي مش فيها بيانات طولها صفر، والبداية بتتخطى
            if (marker == 0xFF || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD9))
            {
                index += 2;
                continue;
            }

            var segmentLength = BinaryPrimitives.ReadUInt16BigEndian(head.Slice(index + 2, 2));
            if (segmentLength < 2)
                return null;

            var isStartOfFrame = marker is 0xC0 or 0xC1 or 0xC2 or 0xC3
                or 0xC5 or 0xC6 or 0xC7 or 0xC9 or 0xCA or 0xCB or 0xCD or 0xCE or 0xCF;

            if (isStartOfFrame && index + 9 <= head.Length)
            {
                var height = BinaryPrimitives.ReadUInt16BigEndian(head.Slice(index + 5, 2));
                var width = BinaryPrimitives.ReadUInt16BigEndian(head.Slice(index + 7, 2));

                return width > 0 && height > 0 ? (width, height) : null;
            }

            index += 2 + segmentLength;
        }

        return null;
    }

    private static byte[] BuildBrandPng()
    {
        // شريط تقدم في النص: مسار رمادي وجزء سماوي فوقه
        const int trackLeft = 200;
        const int trackRight = 1000;
        const int trackTop = 300;
        const int trackBottom = 340;
        const int fillRight = 680;

        var raw = new byte[Height * (1 + Width * 3)];
        var offset = 0;

        for (var y = 0; y < Height; y++)
        {
            raw[offset++] = 0; // فلتر الصف: بدون

            for (var x = 0; x < Width; x++)
            {
                var color = Background;

                if (y >= trackTop && y < trackBottom && x >= trackLeft && x < trackRight)
                    color = x < fillRight ? Fill : Track;

                raw[offset++] = color.R;
                raw[offset++] = color.G;
                raw[offset++] = color.B;
            }
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(raw, 0, raw.Length);

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        var header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0, 4), Width);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4, 4), Height);
        header[8] = 8;  // ٨ بت لكل قناة
        header[9] = 2;  // RGB
        header[10] = 0; // ضغط zlib
        header[11] = 0; // فلترة قياسية
        header[12] = 0; // بدون تداخل

        WriteChunk(png, "IHDR", header);
        WriteChunk(png, "IDAT", compressed.ToArray());
        WriteChunk(png, "IEND", []);

        return png.ToArray();
    }

    private static void WriteChunk(Stream target, string type, byte[] data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)data.Length);
        target.Write(length);

        var typeBytes = new byte[4];
        for (var i = 0; i < 4; i++)
            typeBytes[i] = (byte)type[i];

        target.Write(typeBytes);
        target.Write(data);

        var crc = Crc32(typeBytes, data);
        Span<byte> crcBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBytes, crc);
        target.Write(crcBytes);
    }

    // CRC32 القياسي بتاع PNG
    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];

        for (uint i = 0; i < 256; i++)
        {
            var value = i;

            for (var bit = 0; bit < 8; bit++)
                value = (value & 1) != 0 ? 0xEDB88320u ^ (value >> 1) : value >> 1;

            table[i] = value;
        }

        return table;
    }

    private static uint Crc32(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
    {
        var crc = 0xFFFFFFFFu;

        foreach (var value in first)
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);

        foreach (var value in second)
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);

        return crc ^ 0xFFFFFFFFu;
    }
}
