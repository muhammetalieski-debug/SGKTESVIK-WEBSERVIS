using System.Security.Claims;
using Doruk.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Doruk.Infrastructure.Kimlik;

/// <summary>Oturum çerezine kiracı, ad ve kısıt bilgilerini ekler. Kısıtlar her oturum yenilemesinde yeniden hesaplanır.</summary>
public sealed class DorukClaimsFactory(
    UserManager<Kullanici> userManager,
    RoleManager<Rol> roleManager,
    IOptions<IdentityOptions> options,
    Persistence.DorukDbContext db,
    IConfiguration configuration)
    : UserClaimsPrincipalFactory<Kullanici, Rol>(userManager, roleManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(Kullanici user)
    {
        ArgumentNullException.ThrowIfNull(user);
        var id = await base.GenerateClaimsAsync(user).ConfigureAwait(false);
        id.AddClaim(new Claim(DorukClaims.AdSoyad, user.AdSoyad));

        if (user.TenantId is { } tenantId)
        {
            id.AddClaim(new Claim(DorukClaims.TenantId, tenantId.ToString()));
        }

        if (user.ParolaDegistirmeli)
        {
            id.AddClaim(new Claim(DorukClaims.Kisit, DorukClaims.ParolaDegisimi));
        }

        if (!user.TwoFactorEnabled && await TotpZorunluMu(user).ConfigureAwait(false))
        {
            id.AddClaim(new Claim(DorukClaims.Kisit, DorukClaims.TotpKurulumu));
        }

        return id;
    }

    private async Task<bool> TotpZorunluMu(Kullanici user)
    {
        if (user.TenantId is null)
        {
            // Süper yönetici için varsayılan: zorunlu.
            return configuration.GetValue("Guvenlik:SuperYoneticiTotpZorunlu", true);
        }

        return await db.Tenants.AnyAsync(t => t.Id == user.TenantId && t.TotpZorunlu).ConfigureAwait(false);
    }
}
