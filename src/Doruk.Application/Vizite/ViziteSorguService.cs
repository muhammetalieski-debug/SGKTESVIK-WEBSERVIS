using Doruk.Application.Denetim;
using Doruk.Application.Kasa;
using Doruk.Application.Kullanicilar;
using Doruk.Application.Ortak;
using Doruk.Domain.Kullanicilar;
using Doruk.Domain.Ortak;
using Doruk.Domain.Sgk;
using Doruk.Domain.Vizite;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Vizite;

public sealed record ViziteSorguBaslat(IReadOnlyList<Guid>? IsyeriIdleri);

public sealed record ViziteSorguIsyeriDto(
    Guid IsyeriId, string IsyeriUnvan, string SicilNo, bool Tamamlandi, BaglantiSonucu? Sonuc, string? SgkHataKodu, string? Mesaj, int RaporSayisi, bool SinirdaKaldi, DateTimeOffset? Zaman);

public sealed record ViziteSorguDto(
    Guid Id,
    SorguDurumu Durum,
    int Toplam,
    int Biten,
    int Basarili,
    int Hatali,
    int RaporSayisi,
    DateTimeOffset OlusturmaZamani,
    DateTimeOffset? BaslamaZamani,
    DateTimeOffset? BitisZamani,
    IReadOnlyList<ViziteSorguIsyeriDto>? Isyerleri);

/// <summary>Rapor satırı. TC kimlik numarası yalnızca son iki hanesiyle döner; ad soyad yetkili kullanıcıya çözülür.</summary>
public sealed record ViziteRaporDto(
    Guid Id,
    Guid IsyeriId,
    string IsyeriUnvan,
    string MedulaRaporId,
    string? TcKimlikNoMaskeli,
    string? AdSoyad,
    int? Vaka,
    string? VakaAdi,
    string? RaporDurumu,
    DateOnly? PoliklinikTarihi,
    DateOnly? AyaktaBaslama,
    DateOnly? AyaktaBitis,
    DateOnly? YatarakBaslama,
    DateOnly? YatarakBitis,
    DateOnly? IsbasiKontrol,
    DateTimeOffset SonGorulme);

public sealed record ViziteRaporSorgusu(Guid? IsyeriId, int? Vaka, DateOnly? KontrolBitis, string? Ara);

/// <summary>
/// Toplu Vizite rapor sorgusu (yalnızca okuma). Sorgu kaydı oluşturulur, Worker arka planda işyeri işyeri yürütür.
/// Kullanıcı yalnızca SORGU yetkisi olduğu işyerlerini sorgulayabilir ve görebilir.
/// </summary>
public sealed class ViziteSorguService(IDorukDbContext db, ITenantContext tenant, IsyeriYetkiService yetki, IGizliVeriKoruyucu koruyucu, DenetimKaydedici denetim, TimeProvider saat)
{
    public async Task<ViziteSorguDto> BaslatAsync(ViziteSorguBaslat istek, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(istek);
        var tenantId = tenant.GerekliTenantId;
        if (await db.ViziteSorgulari.AnyAsync(s => s.Durum != SorguDurumu.Tamamlandi, ct).ConfigureAwait(false))
        {
            throw new ConflictException("Devam eden bir toplu Vizite sorgusu var. Bitmesini bekleyin.");
        }

        // Görünür işyerleri zaten SORGU yetkisine göre süzülür; yalnızca Vizite bilgileri tam olanlar alınır.
        var q = db.Workplaces.Where(w => w.Aktif);
        if (istek.IsyeriIdleri is { Count: > 0 } idler)
        {
            foreach (var id in idler.Distinct())
            {
                await yetki.GerekliAsync(id, IsyeriIzni.Sorgu, ct).ConfigureAwait(false);
            }

            q = q.Where(w => idler.Contains(w.Id));
        }

        var isyerleri = await q
            .Where(w => db.IsyeriSgkKimlikleri.Any(k => k.IsyeriId == w.Id && k.KullaniciAdi != null && k.EkKullaniciKodu != null && k.IsyeriSifresi != null))
            .Select(w => w.Id)
            .ToListAsync(ct).ConfigureAwait(false);
        if (isyerleri.Count == 0)
        {
            throw new DomainException("Sorgulanacak işyeri yok: kullanıcı kodu, ek kod ve işyeri şifresi tanımlı işyeri bulunamadı.");
        }

        var sorgu = new ViziteSorgusu(tenantId, tenant.KullaniciId, isyerleri.Count, saat.GetUtcNow());
        db.ViziteSorgulari.Add(sorgu);
        foreach (var id in isyerleri)
        {
            db.ViziteSorguSonuclari.Add(new ViziteSorguSonucu(tenantId, sorgu.Id, id));
        }

        denetim.Ekle(new DenetimOlayi("vizite.toplu_sorgu_baslat", "vizite_sorgu", sorgu.Id.ToString()) { Ayrinti = new { isyeriSayisi = isyerleri.Count } });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return await GetirAsync(sorgu.Id, false, ct).ConfigureAwait(false);
    }

    public async Task<ViziteSorguDto> GetirAsync(Guid id, bool isyerleri, CancellationToken ct)
    {
        var s = await db.ViziteSorgulari.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false)
            ?? throw new NotFoundException("Sorgu bulunamadı.");
        var sonuclar = await (from r in db.ViziteSorguSonuclari.AsNoTracking()
                              join w in db.Workplaces on r.IsyeriId equals w.Id
                              where r.SorguId == id
                              select new { r, w.Unvan, w.SicilNo }).ToListAsync(ct).ConfigureAwait(false);
        var bitenler = sonuclar.Where(x => x.r.Tamamlandi).ToList();
        return new ViziteSorguDto(
            s.Id,
            s.Durum,
            s.Toplam,
            bitenler.Count,
            bitenler.Count(x => x.r.Sonuc == BaglantiSonucu.Basarili),
            bitenler.Count(x => x.r.Sonuc != BaglantiSonucu.Basarili),
            bitenler.Sum(x => x.r.RaporSayisi),
            s.OlusturmaZamani,
            s.BaslamaZamani,
            s.BitisZamani,
            isyerleri
                ? sonuclar.OrderBy(x => x.r.Tamamlandi ? (x.r.Sonuc == BaglantiSonucu.Basarili ? 1 : 0) : 2).ThenBy(x => x.Unvan)
                    .Select(x => new ViziteSorguIsyeriDto(x.r.IsyeriId, x.Unvan, x.SicilNo, x.r.Tamamlandi, x.r.Sonuc, x.r.SgkHataKodu, x.r.Mesaj, x.r.RaporSayisi, x.r.SinirdaKaldi, x.r.Zaman))
                    .ToList()
                : null);
    }

    public async Task<ViziteSorguDto?> SonAsync(CancellationToken ct)
    {
        var id = await db.ViziteSorgulari.AsNoTracking().OrderByDescending(s => s.OlusturmaZamani).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return id is { } i ? await GetirAsync(i, true, ct).ConfigureAwait(false) : null;
    }

    public async Task<Sayfa<ViziteRaporDto>> RaporlarAsync(ViziteRaporSorgusu s, SayfaIstegi istek, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentNullException.ThrowIfNull(istek);
        var tenantId = tenant.GerekliTenantId;
        var q = from r in db.ViziteRaporlari.AsNoTracking()
                join w in db.Workplaces on r.IsyeriId equals w.Id
                select new { r, w.Unvan };
        if (s.IsyeriId is { } iid)
        {
            q = q.Where(x => x.r.IsyeriId == iid);
        }

        if (s.Vaka is { } v)
        {
            q = q.Where(x => x.r.Vaka == v);
        }

        if (s.KontrolBitis is { } kb)
        {
            q = q.Where(x => x.r.IsbasiKontrol != null && x.r.IsbasiKontrol <= kb);
        }

        if (!string.IsNullOrWhiteSpace(s.Ara))
        {
            var desen = $"%{s.Ara.Trim()}%";
            q = q.Where(x => EF.Functions.Like(x.Unvan, desen) || EF.Functions.Like(x.r.MedulaRaporId, desen));
        }

        var toplam = await q.CountAsync(ct).ConfigureAwait(false);
        var satirlar = await q.OrderBy(x => x.r.IsbasiKontrol == null).ThenBy(x => x.r.IsbasiKontrol).ThenByDescending(x => x.r.PoliklinikTarihi)
            .Skip(istek.Atla).Take(istek.GecerliBoyut).ToListAsync(ct).ConfigureAwait(false);

        var sonuc = new List<ViziteRaporDto>(satirlar.Count);
        foreach (var x in satirlar)
        {
            var r = x.r;
            var ad = r.AdSoyad is { } a ? await koruyucu.CozAsync(tenantId, ViziteSorguYurutucu.Baglam(r.IsyeriId, r.MedulaRaporId, "ad"), a, ct).ConfigureAwait(false) : null;
            sonuc.Add(new ViziteRaporDto(r.Id, r.IsyeriId, x.Unvan, r.MedulaRaporId, r.TcSonHaneler is { } t ? "*********" + t : null, ad,
                r.Vaka, r.VakaAdi, r.RaporDurumu, r.PoliklinikTarihi, r.AyaktaBaslama, r.AyaktaBitis, r.YatarakBaslama, r.YatarakBitis, r.IsbasiKontrol, r.SonGorulme));
        }

        return new Sayfa<ViziteRaporDto>(sonuc, toplam, istek.GecerliSayfa, istek.GecerliBoyut);
    }

    /// <summary>Worker için: bekleyen veya yarım kalmış sorgular (tüm kiracılar; sistem kapsamında çağrılır).</summary>
    public async Task<IReadOnlyList<(Guid TenantId, Guid SorguId)>> BekleyenlerAsync(CancellationToken ct) =>
        (await db.ViziteSorgulari.IgnoreQueryFilters().AsNoTracking().Where(s => s.Durum != SorguDurumu.Tamamlandi)
            .OrderBy(s => s.OlusturmaZamani).Select(s => new { s.TenantId, s.Id }).ToListAsync(ct).ConfigureAwait(false))
        .Select(x => (x.TenantId, x.Id)).ToList();

    /// <summary>Worker için (kiracı kapsamında): sorguyu başlatır ve işlenmemiş işyerlerini döner.</summary>
    public async Task<IReadOnlyList<Guid>> CalistirAsync(Guid sorguId, CancellationToken ct)
    {
        var s = await db.ViziteSorgulari.FirstAsync(x => x.Id == sorguId, ct).ConfigureAwait(false);
        s.Baslat(saat.GetUtcNow());
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return await db.ViziteSorguSonuclari.Where(r => r.SorguId == sorguId && !r.Tamamlandi).Select(r => r.IsyeriId).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task BitirAsync(Guid sorguId, CancellationToken ct)
    {
        var s = await db.ViziteSorgulari.FirstAsync(x => x.Id == sorguId, ct).ConfigureAwait(false);
        s.Bitir(saat.GetUtcNow());
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }
}
