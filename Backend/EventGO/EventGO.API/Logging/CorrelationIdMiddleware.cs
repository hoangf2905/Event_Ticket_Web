using Serilog.Context;

namespace EventGO.API.Logging;

/// <summary>
/// NFR14: gắn một CorrelationId cho mỗi request để tra được cả vòng đời
/// request trong log (Serilog) và trong nhật ký quản trị.
/// Nhận lại id client gửi lên nếu hợp lệ (tối đa 64 ký tự, chỉ chữ, số
/// và dấu gạch ngang) để nối log giữa các dịch vụ; còn lại tự sinh mới.
/// </summary>
public sealed class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-Id";
    public const string LogPropertyName = "CorrelationId";
    private const int MaxLength = 64;

    private readonly RequestDelegate _next;

    public CorrelationIdMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[HeaderName].ToString();
        var correlationId = IsValid(incoming)
            ? incoming
            : Guid.NewGuid().ToString("N");

        // AdminAuditLogger đọc TraceIdentifier để ghi vào nhật ký quản trị.
        context.TraceIdentifier = correlationId;
        // Đặt lúc response bắt đầu gửi: trình xử lý lỗi gọi Response.Clear()
        // sẽ xóa header đặt sớm, nên lỗi 500 vẫn phải mang CorrelationId.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty(LogPropertyName, correlationId))
        {
            await _next(context);
        }
    }

    private static bool IsValid(string value) =>
        value.Length is > 0 and <= MaxLength
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
}
