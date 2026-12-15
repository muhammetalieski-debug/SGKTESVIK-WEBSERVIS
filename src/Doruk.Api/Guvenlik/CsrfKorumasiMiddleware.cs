namespace Doruk.Api.Guvenlik;

/// <summary>
/// Çerezle kimlik doğrulanan API'de CSRF koruması: durum değiştiren her istek <c>X-Doruk-Istek</c> başlığı taşımalıdır.
/// Tarayıcılar başka bir siteden bu başlığı CORS ön onayı olmadan gönderemez ve API hiçbir kökene CORS izni vermez.
/// SameSite=Strict oturum çereziyle birlikte ikinci savunma hattıdır.
/// </summary>
internal sealed class CsrfKorumasiMiddleware(RequestDelegate next)
{
    public const string Baslik = "X-Doruk-Istek";

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
            && !HttpMethods.IsGet(context.Request.Method)
            && !HttpMethods.IsHead(context.Request.Method)
            && !HttpMethods.IsOptions(context.Request.Method)
            && !context.Request.Headers.ContainsKey(Baslik))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await Results.Problem(
                title: "İstek reddedildi",
                detail: $"Durum değiştiren isteklerde {Baslik} başlığı zorunludur.",
                statusCode: StatusCodes.Status403Forbidden).ExecuteAsync(context).ConfigureAwait(false);
            return;
        }

        await next(context).ConfigureAwait(false);
    }
}
