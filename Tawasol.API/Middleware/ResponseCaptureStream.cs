using System.Text;

namespace Tawasol.API.Middleware;

/// <summary>
/// بيمسك أول حد معين من الرد عشان نقراه، ولو الرد أكبر بيكمّل تمرير
/// مباشر للعميل من غير تحليل.
///
/// ممنوع أي كتابة متزامنة على البث الداخلي: بث رد Kestrel بيرفضها
/// (Synchronous operations are disallowed) والطلب كله بيقع 500، وده
/// اللي حصل مع سجل تغييرات بيان الإصدار لما الرد عدّى الحد بسبب
/// لقطتي قبل/بعد في كل سطر. عشان كده التمرير بعد الحد بيحصل
/// بـWriteAsync بس، والكتابة المتزامنة لو جت من أي مسار بتتخزن
/// مؤقتًا وتتبعت غير متزامن بترتيبها في CompleteAsync أو قبل أول
/// كتابة غير متزامنة بعدها.
/// </summary>
internal sealed class ResponseCaptureStream(Stream inner, int limit) : Stream
{
    private readonly MemoryStream _buffer = new();
    private readonly MemoryStream _pendingSync = new();
    private bool _passthrough;
    private bool _overflowed;

    public string? CapturedBody { get; private set; }

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    // مفيش Flush متزامن على البث الداخلي أبدًا؛ الإفراغ الحقيقي
    // بيحصل غير متزامن في CompleteAsync.
    public override void Flush()
    {
    }

    public override async Task FlushAsync(CancellationToken cancellationToken)
    {
        if (!_passthrough)
            return;
        await FlushPendingAsync(cancellationToken);
        await inner.FlushAsync(cancellationToken);
    }

    public override void Write(byte[] buffer, int offset, int count) =>
        Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (!_passthrough && _pendingSync.Length == 0
            && _buffer.Length + buffer.Length <= limit)
        {
            _buffer.Write(buffer);
            return;
        }

        // كتابة متزامنة بعد الحد أو بعد بدء التمرير: تتخزن وتتبعت
        // غير متزامن بترتيبها، بدل ما تقع على بث Kestrel.
        _overflowed = true;
        _pendingSync.Write(buffer);
    }

    public override Task WriteAsync(
        byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask WriteAsync(
        ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_passthrough)
        {
            // أي جزء متزامن متخزن يتبعت الأول عشان الترتيب ما يتلخبطش.
            await FlushPendingAsync(cancellationToken);
            await inner.WriteAsync(buffer, cancellationToken);
            return;
        }

        if (_buffer.Length + _pendingSync.Length + buffer.Length > limit)
        {
            _overflowed = true;
            _passthrough = true;
            await FlushPendingAsync(cancellationToken);
            await inner.WriteAsync(buffer, cancellationToken);
            return;
        }

        _buffer.Write(buffer.Span);
    }

    // بيكمّل الرد للعميل ويحفظ النص اللي اتقرأ (لو الرد عدّى الحد بيتجاهله)
    public async Task CompleteAsync(CancellationToken cancellationToken)
    {
        if (!_overflowed)
        {
            CapturedBody = _buffer.Length > 0
                ? Encoding.UTF8.GetString(_buffer.GetBuffer(), 0, (int)_buffer.Length)
                : string.Empty;
        }

        await FlushPendingAsync(cancellationToken);
        await inner.FlushAsync(cancellationToken);
    }

    private async Task FlushPendingAsync(CancellationToken cancellationToken)
    {
        // كتابة ذاكرة مباشرة، مش CopyToAsync: مساره الافتراضي ممكن
        // يوصل لكتابة متزامنة على البث الداخلي.
        if (_buffer.Length > 0)
        {
            await inner.WriteAsync(
                _buffer.GetBuffer().AsMemory(0, (int)_buffer.Length),
                cancellationToken);
            _buffer.SetLength(0);
        }

        if (_pendingSync.Length > 0)
        {
            await inner.WriteAsync(
                _pendingSync.GetBuffer().AsMemory(0, (int)_pendingSync.Length),
                cancellationToken);
            _pendingSync.SetLength(0);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _buffer.Dispose();
            _pendingSync.Dispose();
        }
        base.Dispose(disposing);
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) =>
        throw new NotSupportedException();
    public override void SetLength(long value) =>
        throw new NotSupportedException();
}
