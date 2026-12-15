using Serilog.Context;

namespace Doruk.Api.Hosting;

/// <summary>
/// Her isteğe bir korelasyon kimliği atar. İstemci geçerli bir <c>X-Correlation-Id</c> gönderirse o kullanılır,
/// aksi hâlde yeni bir kimlik üretilir. Kimlik yanıt başlığına, <see cref="HttpContext.TraceIdentifier"/>'a ve
/// log bağlamına yazılır.
/// </summary>
internal sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-Id";
    public const string LogProperty = "CorrelationId";
    private const int MaxLength = 64;

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = IsValid(context.Request.Headers[HeaderName].ToString())
            ? context.Request.Headers[HeaderName].ToString()
            : Guid.NewGuid().ToString("N");

        context.TraceIdentifier = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty(LogProperty, correlationId))
        {
            await next(context).ConfigureAwait(false);
        }
    }

    /// <summary>Log enjeksiyonunu önlemek için yalnızca harf, rakam, '-' ve '_' kabul edilir.</summary>
    internal static bool IsValid(string? value) =>
        !string.IsNullOrEmpty(value)
        && value.Length <= MaxLength
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
