using System.Security.Claims;
using System.Text.Encodings.Web;
using Doruk.Infrastructure.Kimlik;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Doruk.IntegrationTests;

/// <summary>
/// Yalnızca testlerde: kimliği istek başlıklarından kurar. Üretim kodunda böyle bir şema yoktur;
/// gerçek kimlik doğrulama Faz 1 / P3'te gelecek.
/// </summary>
internal sealed class TestAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string Sema = "Test";
    public const string TenantBaslik = "X-Test-Tenant";
    public const string RolBaslik = "X-Test-Roller";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(RolBaslik, out var roller))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, "test-kullanici") };
        claims.AddRange(roller.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries).Select(r => new Claim(ClaimTypes.Role, r)));
        if (Request.Headers.TryGetValue(TenantBaslik, out var tenant))
        {
            claims.Add(new Claim(DorukClaims.TenantId, tenant.ToString()));
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Sema));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Sema)));
    }
}
