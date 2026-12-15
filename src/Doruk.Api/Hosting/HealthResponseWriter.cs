using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Doruk.Api.Hosting;

/// <summary>
/// Sağlık yanıtını JSON olarak yazar. Yalnızca durum adları döner; hata mesajı veya istisna ayrıntısı
/// dışarı verilmez (bağlantı dizesi gibi bilgilerin sızmaması için).
/// </summary>
internal static class HealthResponseWriter
{
    public static Task WriteAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        var payload = new
        {
            durum = report.Status.ToString(),
            sureMs = (int)report.TotalDuration.TotalMilliseconds,
            kontroller = report.Entries.ToDictionary(e => e.Key, e => e.Value.Status.ToString()),
        };
        return JsonSerializer.SerializeAsync(context.Response.Body, payload, cancellationToken: context.RequestAborted);
    }
}
