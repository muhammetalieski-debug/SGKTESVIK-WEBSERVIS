using Doruk.Infrastructure.Kasa;
using Doruk.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;

namespace Doruk.Infrastructure.Kimlik;

/// <summary>
/// Kullanıcı belirteçlerini (TOTP gizli anahtarı, kurtarma kodları) kullanıcının firma veri anahtarıyla şifreli saklar.
/// Kiracısız kullanıcılar (süper yönetici) sistem anahtarını kullanır.
/// </summary>
internal sealed class DorukUserStore(DorukDbContext context, GizliVeriKoruyucu koruyucu, IdentityErrorDescriber? describer = null)
    : UserStore<Kullanici, Rol, DorukDbContext, Guid>(context, describer)
{
    public override async Task SetTokenAsync(Kullanici user, string loginProvider, string name, string? value, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var deger = value is null
            ? null
            : await koruyucu.MetinSifreleAsync(user.TenantId, Baglam(user.Id, loginProvider, name), value, cancellationToken).ConfigureAwait(false);
        await base.SetTokenAsync(user, loginProvider, name, deger, cancellationToken).ConfigureAwait(false);
    }

    public override async Task<string?> GetTokenAsync(Kullanici user, string loginProvider, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var deger = await base.GetTokenAsync(user, loginProvider, name, cancellationToken).ConfigureAwait(false);

        // Şifresiz değer yalnızca P4 öncesinden kalabilir; açılışta KasaBaslatici şifreler.
        return GizliVeriKoruyucu.Sifreli(deger)
            ? await koruyucu.MetinCozAsync(user.TenantId, Baglam(user.Id, loginProvider, name), deger!, cancellationToken).ConfigureAwait(false)
            : deger;
    }

    internal static string Baglam(Guid kullaniciId, string saglayici, string ad) => $"kullanici/{kullaniciId:N}/belirtec/{saglayici}/{ad}";
}
