namespace Doruk.Api.Hosting;

/// <summary>
/// Yanıtlara güvenli başlıkları ekler. API yanıtlarında CSP en kısıtlı hâldedir. Web arayüzü dosyalarında
/// yalnızca aynı kökenden betik, stil, görsel ve API çağrısına izin verilir (satır içi betik yok).
/// </summary>
internal sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers.ContentSecurityPolicy = Arayuz(context.Request.Path)
                ? "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self'; font-src 'self'; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'"
                : "default-src 'none'; frame-ancestors 'none'";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Cross-Origin-Resource-Policy"] = "same-origin";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            if (headers.CacheControl.Count == 0)
            {
                // Derlenmiş arayüz dosyalarının adı içerik özeti taşır; uzun süre önbelleğe alınabilir.
                headers.CacheControl = context.Request.Path.StartsWithSegments("/assets", StringComparison.OrdinalIgnoreCase)
                    ? "public, max-age=31536000, immutable"
                    : "no-store";
            }
            return Task.CompletedTask;
        });
        return next(context);
    }

    private static bool Arayuz(PathString yol) =>
        !yol.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
        && !yol.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase)
        && !yol.StartsWithSegments("/openapi", StringComparison.OrdinalIgnoreCase);
}
