using Doruk.Application.Denetim;
using Doruk.Domain.Denetim;

namespace Doruk.Api.Hosting;

/// <summary>
/// Oturum açmış bir kullanıcının isteği 403 ile reddedildiğinde denetim kaydı yazar (politika veya işyeri
/// yetkisi reddi). Kayıt ayrı bir kapsamda yazılır; reddedilen isteğin yarım kalan değişiklikleri kaydedilmez.
/// Yalnızca yöntem ve rota şablonu yazılır (ör. <c>PUT /api/v1/isyerleri/{id:guid}/sgk-kimlik/</c>); sorgu dizesi
/// ve gövde yazılmaz.
/// </summary>
internal sealed partial class ErisimReddiDenetimiMiddleware(RequestDelegate next, IServiceScopeFactory kapsamlar, ILogger<ErisimReddiDenetimiMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        await next(context).ConfigureAwait(false);

        if (context.Response.StatusCode != StatusCodes.Status403Forbidden || context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var rota = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "(eşleşmeyen rota)";
        try
        {
            await using var kapsam = kapsamlar.CreateAsyncScope();
            var denetim = kapsam.ServiceProvider.GetRequiredService<DenetimKaydedici>();
            await denetim.KaydetAsync(
                new DenetimOlayi("erisim.reddedildi", "istek", $"{context.Request.Method} {rota}") { Sonuc = DenetimSonucu.Reddedildi },
                context.RequestAborted).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Denetim yazılamazsa yanıt zaten gönderilmiştir; hata loglanır.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogYazilamadi(logger, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Erişim reddi denetim kaydına yazılamadı")]
    private static partial void LogYazilamadi(ILogger logger, Exception ex);
}
