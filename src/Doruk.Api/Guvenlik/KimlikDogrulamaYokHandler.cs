using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Doruk.Api.Guvenlik;

/// <summary>
/// Geçici kimlik doğrulama şeması: hiçbir isteği doğrulamaz, korumalı uçlar 401 döner.
/// Faz 1 / P3'te ASP.NET Core Identity + TOTP ile değiştirilecek. Varsayılan olarak "kapalı" çalışmak için vardır.
/// </summary>
internal sealed class KimlikDogrulamaYokHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string Sema = "Yok";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());
}
