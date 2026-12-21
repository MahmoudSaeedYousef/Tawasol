using System.Text;
using Tawasol.API.Middleware;
using Xunit;

namespace Tawasol.Tests.Api;

// بث التقاط الرد في وسيط تسجيل أخطاء الأعمال: الردود اللي بتعدي
// حد الالتقاط (64KB) لازم تعدي للعميل كاملة من غير أي كتابة
// متزامنة على بث Kestrel، لأنه بيرفضها والطلب بيقع 500 — وده
// اللي حصل مع سجل تغييرات بيان الإصدار (لقطتا قبل/بعد في كل
// سطر خلّت الرد يعدي الحد).
public class ResponseCaptureStreamTests
{
    // بث زي Kestrel: الكتابة والـFlush المتزامنين ممنوعين.
    private sealed class KestrelLikeStream : Stream
    {
        public MemoryStream Sink { get; } = new();

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() =>
            throw new InvalidOperationException(
                "Synchronous operations are disallowed.");

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new InvalidOperationException(
                "Synchronous operations are disallowed. Call WriteAsync " +
                "or set AllowSynchronousIO to true instead.");

        public override ValueTask WriteAsync(
            ReadOnlyMemory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            Sink.Write(buffer.Span);
            return ValueTask.CompletedTask;
        }

        public override Task FlushAsync(CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();
        public override void SetLength(long value) =>
            throw new NotSupportedException();
    }

    [Fact]
    public async Task Large_async_response_passes_through_intact_without_sync_write()
    {
        var inner = new KestrelLikeStream();
        var capture = new ResponseCaptureStream(inner, limit: 64 * 1024);
        var chunk = new byte[8192];
        Array.Fill(chunk, (byte)'x');

        // 128KB على دفعات، زي JSON سجل تغييرات بيان الإصدار.
        for (var i = 0; i < 16; i++)
            await capture.WriteAsync(chunk, 0, chunk.Length);
        await capture.CompleteAsync(default);

        Assert.Equal(16 * chunk.Length, inner.Sink.Length);
        Assert.Null(capture.CapturedBody);
    }

    [Fact]
    public async Task Small_response_is_captured_and_delivered_on_complete()
    {
        var inner = new KestrelLikeStream();
        var capture = new ResponseCaptureStream(inner, limit: 64 * 1024);
        var body = Encoding.UTF8.GetBytes(
            "{\"isSuccess\":false,\"message\":\"فشل\"}");

        await capture.WriteAsync(body, 0, body.Length);
        await capture.CompleteAsync(default);

        Assert.Equal(body, inner.Sink.ToArray());
        Assert.Equal(Encoding.UTF8.GetString(body), capture.CapturedBody);
    }

    [Fact]
    public async Task Sync_writes_over_the_limit_are_delivered_intact_on_complete()
    {
        var inner = new KestrelLikeStream();
        var capture = new ResponseCaptureStream(inner, limit: 1024);
        var chunk = new byte[512];
        Array.Fill(chunk, (byte)'y');

        for (var i = 0; i < 6; i++)
            capture.Write(chunk, 0, chunk.Length);
        capture.Flush();
        await capture.CompleteAsync(default);

        Assert.Equal(6 * chunk.Length, inner.Sink.Length);
        Assert.Null(capture.CapturedBody);
    }

    [Fact]
    public async Task Sync_chunk_after_passthrough_keeps_its_order()
    {
        var inner = new KestrelLikeStream();
        var capture = new ResponseCaptureStream(inner, limit: 1024);

        await capture.WriteAsync(new byte[2048], 0, 2048);
        capture.Write(Encoding.UTF8.GetBytes("SYNC"));
        await capture.WriteAsync(Encoding.UTF8.GetBytes("ASYNC"));
        await capture.CompleteAsync(default);

        var delivered = Encoding.UTF8.GetString(inner.Sink.ToArray());
        Assert.EndsWith("SYNCASYNC", delivered);
        Assert.Equal(2048 + 4 + 5, inner.Sink.Length);
    }
}
