using Doruk.Application.Denetim;
using Doruk.Application.Ortak;
using Doruk.Domain.Kiracilar;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Kiracilar;

public sealed record KiraciDto(Guid Id, string Ad, TenantType Tip, bool Aktif, bool TotpZorunlu, DateTimeOffset OlusturmaZamani, uint Surum);

public sealed record KiraciOlustur(string Ad, TenantType Tip, bool TotpZorunlu = false);

public sealed record KiraciGuncelle(string Ad, TenantType Tip, bool Aktif, bool TotpZorunlu, uint Surum);

/// <summary>Kiracı yönetimi. Kiracı oluşturma ve değiştirme yalnızca süper yöneticiye açıktır (API politikası).</summary>
public sealed class KiraciService(IDorukDbContext db, ITenantContext tenant, DenetimKaydedici denetim)
{
    public async Task<Sayfa<KiraciDto>> ListeleAsync(SayfaIstegi istek, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(istek);
        var sorgu = Gorunur().OrderBy(t => t.Ad);
        var toplam = await sorgu.CountAsync(ct).ConfigureAwait(false);
        var kayitlar = await sorgu.Skip(istek.Atla).Take(istek.GecerliBoyut)
            .Select(t => new KiraciDto(t.Id, t.Ad, t.Tip, t.Aktif, t.TotpZorunlu, t.OlusturmaZamani, t.Surum))
            .ToListAsync(ct).ConfigureAwait(false);
        return new Sayfa<KiraciDto>(kayitlar, toplam, istek.GecerliSayfa, istek.GecerliBoyut);
    }

    public async Task<KiraciDto> GetirAsync(Guid id, CancellationToken ct)
    {
        var t = await Bul(id, ct).ConfigureAwait(false);
        return Dto(t);
    }

    public async Task<KiraciDto> OlusturAsync(KiraciOlustur komut, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(komut);
        var t = new Tenant(komut.Ad, komut.Tip);
        t.TotpZorunluAyarla(komut.TotpZorunlu);
        db.Tenants.Add(t);
        denetim.Ekle(new DenetimOlayi("kiraci.olustur", "kiraci", t.Id.ToString()) { Ayrinti = new { tip = t.Tip.ToString(), totpZorunlu = t.TotpZorunlu } });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Dto(t);
    }

    public async Task<KiraciDto> GuncelleAsync(Guid id, KiraciGuncelle komut, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(komut);
        var t = await Bul(id, ct).ConfigureAwait(false);
        SurumKontrolu.Dogrula(t.Surum, komut.Surum);
        t.Guncelle(komut.Ad, komut.Tip, komut.Aktif);
        t.TotpZorunluAyarla(komut.TotpZorunlu);
        denetim.Ekle(new DenetimOlayi("kiraci.guncelle", "kiraci", t.Id.ToString()) { Ayrinti = new { tip = t.Tip.ToString(), aktif = t.Aktif, totpZorunlu = t.TotpZorunlu } });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Dto(t);
    }

    /// <summary>Süper yönetici tüm kiracıları, diğer kullanıcılar yalnızca kendi kiracısını görür.</summary>
    private IQueryable<Tenant> Gorunur() =>
        tenant.SuperYonetici ? db.Tenants : db.Tenants.Where(t => t.Id == tenant.TenantId);

    private async Task<Tenant> Bul(Guid id, CancellationToken ct) =>
        await Gorunur().FirstOrDefaultAsync(t => t.Id == id, ct).ConfigureAwait(false)
        ?? throw new NotFoundException("Kiracı bulunamadı.");

    private static KiraciDto Dto(Tenant t) => new(t.Id, t.Ad, t.Tip, t.Aktif, t.TotpZorunlu, t.OlusturmaZamani, t.Surum);
}
