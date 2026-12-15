using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Tawasol.Application.Common.Settings;
using Tawasol.Application.Interfaces.Services;

namespace Tawasol.API.Middleware;

/// <summary>
/// بيسجل الحالات اللي بترجع 200 بس isSuccess=false (فشل منطق أعمال من غير استثناء)،
/// ولو LogClientErrors مفعّل بيسجل كمان 4xx اللي مش وراها استثناء.
/// الاستثناءات بتتسجل في ExceptionHandlingMiddleware، والعلامة في HttpContext.Items بتمنع التكرار.
/// </summary>
public class BusinessErrorLoggingMiddleware(
    RequestDelegate next,
    ILogger<BusinessErrorLoggingMiddleware> logger,
    IOptions<ErrorLogOptions> options)
{
    // أقصى حجم للرد اللي بنقراه عشان نعرف isSuccess. أكبر من كده بيتبعت للعميل من غير تحليل
    private const int MaxCapturedBytes = 64 * 1024;

    private readonly ErrorLogOptions _options = options.Value;

    public async Task InvokeAsync(HttpContext context, ICaseUpdateService caseUpdateService)
    {
        var startedAt = Stopwatch.GetTimestamp();
        var originalBody = context.Response.Body;
        ResponseCaptureStream? capture = null;

        if (ShouldCapture(context))
        {
            capture = new ResponseCaptureStream(originalBody, MaxCapturedBytes);
            context.Response.Body = capture;
        }

        try
        {
            await next(context);
        }
        finally
        {
            if (capture is not null)
            {
                context.Response.Body = originalBody;
                try
                {
                    await capture.CompleteAsync(context.RequestAborted);
                }
                catch
                {
                    // العميل قطع الاتصال أثناء الإرسال: مفيش حاجة تتسجل
                }
            }
        }

        try
        {
            var loggedCategory = LogIfNeeded(context, capture, startedAt);
            if (loggedCategory is not null)
            {
                // شاشة سجل الأخطاء عند الحكيم تتحدث لحظياً؛ البث مايوقعش الطلب
                try
                {
                    await caseUpdateService.NotifyErrorLogCreatedAsync(
                        loggedCategory, context.Response.StatusCode);
                }
                catch { }
            }
        }
        catch
        {
            // التسجيل مايوقعش الطلب أبداً
        }
    }

    private string? LogIfNeeded(HttpContext context, ResponseCaptureStream? capture, long startedAt)
    {
        if (context.Items.ContainsKey(ErrorLogFields.AlreadyLoggedKey))
            return null;

        var status = context.Response.StatusCode;

        if (status >= 400)
        {
            if (!_options.LogClientErrors)
                return null;

            logger.LogError(ErrorLogFields.Template,
                ErrorLogFields.Build(context, ErrorLogFields.HttpErrorCategory, startedAt));
            return ErrorLogFields.HttpErrorCategory;
        }

        if (capture?.CapturedBody is not { Length: > 0 } body)
            return null;

        if (!IsBusinessFailure(body))
            return null;

        logger.LogError(ErrorLogFields.Template,
            ErrorLogFields.Build(context, ErrorLogFields.BusinessFailureCategory, startedAt));
        return ErrorLogFields.BusinessFailureCategory;
    }

    // الردود اللي بنقراها: مسارات /api بس، ومش تنزيل الملفات
    private static bool ShouldCapture(HttpContext context)
    {
        var path = context.Request.Path;
        if (!path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
            return false;

        return !path.StartsWithSegments("/api/files", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsBusinessFailure(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            return false;

        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (string.Equals(property.Name, "isSuccess", StringComparison.OrdinalIgnoreCase))
                return property.Value.ValueKind == JsonValueKind.False;
        }

        return false;
    }
}

/// <summary>
/// بيمسك أول MaxCapturedBytes من الرد عشان نقراه، ولو الرد أكبر بيكمّل تمرير مباشر للعميل.
/// </summary>
internal sealed class ResponseCaptureStream(Stream inner, int limit) : Stream
{
    private readonly MemoryStream _buffer = new();
    private bool _passthrough;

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

    public override void Flush()
    {
        if (_passthrough) inner.Flush();
    }

    public override Task FlushAsync(CancellationToken cancellationToken) =>
        _passthrough ? inner.FlushAsync(cancellationToken) : Task.CompletedTask;

    public override void Write(byte[] buffer, int offset, int count) =>
        Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (!_passthrough && _buffer.Length + buffer.Length > limit)
            FlushBufferToInner();

        if (_passthrough) inner.Write(buffer);
        else _buffer.Write(buffer);
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (!_passthrough && _buffer.Length + buffer.Length > limit)
            FlushBufferToInner();

        if (_passthrough) return inner.WriteAsync(buffer, cancellationToken);

        _buffer.Write(buffer.Span);
        return ValueTask.CompletedTask;
    }

    // بيكمّل الرد للعميل ويحفظ النص اللي اتقرأ (لو الرد عدّى الحد بيتجاهله)
    public async Task CompleteAsync(CancellationToken cancellationToken)
    {
        if (!_passthrough)
        {
            CapturedBody = _buffer.Length > 0
                ? Encoding.UTF8.GetString(_buffer.GetBuffer(), 0, (int)_buffer.Length)
                : string.Empty;

            if (_buffer.Length > 0)
            {
                _buffer.Position = 0;
                await _buffer.CopyToAsync(inner, cancellationToken);
            }
        }

        await inner.FlushAsync(cancellationToken);
    }

    private void FlushBufferToInner()
    {
        _passthrough = true;
        if (_buffer.Length == 0) return;

        _buffer.Position = 0;
        _buffer.CopyTo(inner);
        _buffer.SetLength(0);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _buffer.Dispose();
        base.Dispose(disposing);
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
