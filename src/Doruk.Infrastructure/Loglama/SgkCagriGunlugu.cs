using Doruk.Application.Denetim;
using Doruk.Application.Ortak;
using Doruk.Domain.Denetim;
using Doruk.Infrastructure.Persistence;

namespace Doruk.Infrastructure.Loglama;

/// <summary>SGK çağrısını maskeleyip isteği yapanın firmasına yazar.</summary>
internal sealed class SgkCagriGunlugu(DorukDbContext db, ITenantContext tenant, IIstekBaglami istek) : ISgkCagriGunlugu
{
    public async Task YazAsync(SgkCagrisi cagri, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(cagri);
        db.SgkCagriKayitlari.Add(new SgkCagriKaydi(
            tenant.GerekliTenantId,
            cagri.IsyeriId,
            cagri.Servis,
            cagri.Islem,
            cagri.Baslangic,
            (int)Math.Min(int.MaxValue, Math.Max(0, cagri.Sure.TotalMilliseconds)),
            cagri.HttpDurum,
            cagri.SgkHataKodu,
            cagri.Basarili,
            LogMaskeleyici.Maskele(cagri.Istek),
            LogMaskeleyici.Maskele(cagri.Yanit),
            istek.KorelasyonId));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }
}
