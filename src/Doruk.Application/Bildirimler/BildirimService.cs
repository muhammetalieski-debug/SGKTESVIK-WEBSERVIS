using Doruk.Application.Ortak;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Bildirimler;

public sealed record BildirimDto(Guid Id, string Tur, string Baslik, string Mesaj, Guid? IsyeriId, DateTimeOffset OlusturmaZamani, DateTimeOffset? OkunmaZamani);

/// <summary>Oturumdaki kullanıcının uygulama içi bildirimleri. Kullanıcı yalnızca kendi bildirimlerini görür.</summary>
public sealed class BildirimService(IDorukDbContext db, ITenantContext tenant, TimeProvider saat)
{
    public async Task<Sayfa<BildirimDto>> ListeleAsync(bool yalnizOkunmamis, SayfaIstegi istek, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(istek);
        var kullanici = Kullanici();
        var q = db.Bildirimler.AsNoTracking().Where(b => b.KullaniciId == kullanici);
        if (yalnizOkunmamis)
        {
            q = q.Where(b => b.OkunmaZamani == null);
        }

        var toplam = await q.CountAsync(ct).ConfigureAwait(false);
        var kayitlar = await q.OrderByDescending(b => b.OlusturmaZamani).ThenByDescending(b => b.Id)
            .Skip(istek.Atla).Take(istek.GecerliBoyut)
            .Select(b => new BildirimDto(b.Id, b.Tur, b.Baslik, b.Mesaj, b.IsyeriId, b.OlusturmaZamani, b.OkunmaZamani))
            .ToListAsync(ct).ConfigureAwait(false);
        return new Sayfa<BildirimDto>(kayitlar, toplam, istek.GecerliSayfa, istek.GecerliBoyut);
    }

    public async Task OkunduAsync(Guid id, CancellationToken ct)
    {
        var kullanici = Kullanici();
        var b = await db.Bildirimler.FirstOrDefaultAsync(x => x.Id == id && x.KullaniciId == kullanici, ct).ConfigureAwait(false)
            ?? throw new NotFoundException("Bildirim bulunamadı.");
        b.Okundu(saat.GetUtcNow());
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    private Guid Kullanici()
    {
        _ = tenant.GerekliTenantId;
        return tenant.KullaniciId ?? throw new ForbiddenException("Bildirimler için oturum gerekir.");
    }
}
