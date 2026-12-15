using Doruk.Application.Ortak;
using Doruk.Application.Vizite;
using Doruk.Domain.Sgk;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Panel;

/// <summary>Ana sayfa özeti. Yalnızca sayılar ve işyeri unvanları; şifre, kullanıcı kodu veya kişi bilgisi içermez.</summary>
public sealed record PanelOzeti(
    int SirketSayisi,
    int IsyeriSayisi,
    int KimlikTamam,
    int KimlikEksik,
    ViziteBaglantiOzeti Vizite,
    int RaporSayisi,
    int KontrolBugun,
    int KontrolYediGun,
    int KontrolGecmis,
    IReadOnlyList<SayimSatiri> VakaDagilimi,
    IReadOnlyList<SayimSatiri> HataDagilimi,
    ViziteSorguDto? SonSorgu);

/// <summary>İşyerlerinin Vizite girişindeki son durumu (bağlantı testi veya toplu sorgu).</summary>
public sealed record ViziteBaglantiOzeti(int Basarili, int HataliKimlik, int DigerHata, int Denenmedi, int Kilitli);

public sealed record SayimSatiri(string Anahtar, string Etiket, int Sayi);

/// <summary>İşyeri listesindeki durum filtresi.</summary>
public enum IsyeriDurumFiltresi
{
    Tumu,
    KimlikEksik,
    Basarili,
    Hatali,
    Denenmedi,
    Kilitli,
}

/// <summary>İşyeri listesi satırı. SGK kimlik bilgisinden yalnızca hangi alanların dolu olduğu döner.</summary>
public sealed record IsyeriDurumSatiri(
    Guid Id,
    Guid SirketId,
    string SirketUnvan,
    string Unvan,
    string SicilNo,
    bool Aktif,
    bool KullaniciKoduVar,
    bool EkKodVar,
    bool IsyeriSifresiVar,
    bool SistemSifresiVar,
    BaglantiSonucu? ViziteSonuc,
    string? ViziteHataKodu,
    DateTimeOffset? ViziteSonDeneme,
    bool Kilitli,
    int RaporSayisi)
{
    public bool KimlikTamam => KullaniciKoduVar && EkKodVar && IsyeriSifresiVar;
}

/// <summary>
/// Ana sayfa göstergeleri ve işyeri durum listesi. Kayıtlar kiracı ve işyeri yetkisi sorgu filtreleriyle süzülür;
/// kullanıcı yalnızca SORGU yetkisi olduğu işyerlerinin sayılarını görür.
/// </summary>
public sealed class PanelService(IDorukDbContext db, ViziteSorguService vizite, TimeProvider saat)
{
    public async Task<PanelOzeti> OzetAsync(CancellationToken ct)
    {
        var bugun = DateOnly.FromDateTime(saat.GetLocalNow().DateTime);
        var satirlar = (await Satirlar().Where(x => x.Aktif).ToListAsync(ct).ConfigureAwait(false)).Select(Donustur).ToList();
        var sirketSayisi = satirlar.Select(x => x.SirketId).Distinct().Count();

        var raporlar = from r in db.ViziteRaporlari.AsNoTracking()
                       join w in db.Workplaces on r.IsyeriId equals w.Id
                       where w.Aktif
                       select r;
        var raporSayisi = await raporlar.CountAsync(ct).ConfigureAwait(false);
        var yediGun = bugun.AddDays(7);
        var kontrolBugun = await raporlar.CountAsync(r => r.IsbasiKontrol == bugun, ct).ConfigureAwait(false);
        var kontrolYedi = await raporlar.CountAsync(r => r.IsbasiKontrol > bugun && r.IsbasiKontrol <= yediGun, ct).ConfigureAwait(false);
        var kontrolGecmis = await raporlar.CountAsync(r => r.IsbasiKontrol < bugun, ct).ConfigureAwait(false);
        var vakalar = (await raporlar.GroupBy(r => new { r.Vaka, r.VakaAdi }).Select(g => new { g.Key.Vaka, g.Key.VakaAdi, Sayi = g.Count() })
                .ToListAsync(ct).ConfigureAwait(false))
            .GroupBy(x => x.Vaka)
            .Select(g => new SayimSatiri(
                g.Key?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-",
                g.Select(x => x.VakaAdi).FirstOrDefault(a => !string.IsNullOrWhiteSpace(a)) ?? (g.Key is null ? "Belirtilmemiş" : $"Vaka {g.Key}"),
                g.Sum(x => x.Sayi)))
            .OrderByDescending(x => x.Sayi)
            .ToList();

        var son = await vizite.SonAsync(ct).ConfigureAwait(false);
        var hatalar = new List<SayimSatiri>();
        if (son?.Isyerleri is { } sonuclar)
        {
            var kodlar = await db.SgkHataKodlari.AsNoTracking().Where(k => k.Servis == SgkServisi.Vizite)
                .ToDictionaryAsync(k => k.Kod, k => k.Mesaj, ct).ConfigureAwait(false);
            hatalar = [.. sonuclar.Where(x => x.Tamamlandi && x.Sonuc != BaglantiSonucu.Basarili)
                .GroupBy(x => (x.Sonuc, x.SgkHataKodu))
                .Select(g => new SayimSatiri(
                    g.Key.SgkHataKodu ?? g.Key.Sonuc?.ToString() ?? "-",
                    Etiket(g.Key.Sonuc, g.Key.SgkHataKodu, kodlar),
                    g.Count()))
                .OrderByDescending(x => x.Sayi)];
        }

        return new PanelOzeti(
            sirketSayisi,
            satirlar.Count,
            satirlar.Count(x => x.KimlikTamam),
            satirlar.Count(x => !x.KimlikTamam),
            new ViziteBaglantiOzeti(
                satirlar.Count(x => x.ViziteSonuc == BaglantiSonucu.Basarili),
                satirlar.Count(x => x.ViziteSonuc == BaglantiSonucu.HataliKimlik),
                satirlar.Count(x => x.ViziteSonuc is { } s && s != BaglantiSonucu.Basarili && s != BaglantiSonucu.HataliKimlik),
                satirlar.Count(x => x.ViziteSonuc is null),
                satirlar.Count(x => x.Kilitli)),
            raporSayisi,
            kontrolBugun,
            kontrolYedi,
            kontrolGecmis,
            vakalar,
            hatalar,
            son is null ? null : son with { Isyerleri = null });
    }

    public async Task<Sayfa<IsyeriDurumSatiri>> IsyerleriAsync(string? ara, IsyeriDurumFiltresi durum, SayfaIstegi istek, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(istek);
        var q = Satirlar();
        if (!string.IsNullOrWhiteSpace(ara))
        {
            // Büyük/küçük harf duyarsız arama (veritabanının upper() işleviyle).
            var desen = $"%{ara.Trim().ToUpperInvariant()}%";
#pragma warning disable CA1304, CA1311 // SQL'e upper() olarak çevrilir; .NET kültürü kullanılmaz.
            q = q.Where(x => EF.Functions.Like(x.Unvan.ToUpper(), desen) || EF.Functions.Like(x.SirketUnvan.ToUpper(), desen) || EF.Functions.Like(x.SicilNo, desen));
#pragma warning restore CA1304, CA1311
        }

        q = durum switch
        {
            IsyeriDurumFiltresi.KimlikEksik => q.Where(x => !(x.KullaniciKoduVar && x.EkKodVar && x.IsyeriSifresiVar)),
            IsyeriDurumFiltresi.Basarili => q.Where(x => x.ViziteSonuc == BaglantiSonucu.Basarili),
            IsyeriDurumFiltresi.Hatali => q.Where(x => x.ViziteSonuc != null && x.ViziteSonuc != BaglantiSonucu.Basarili),
            IsyeriDurumFiltresi.Denenmedi => q.Where(x => x.ViziteSonuc == null),
            IsyeriDurumFiltresi.Kilitli => q.Where(x => x.Kilitli),
            _ => q,
        };

        var toplam = await q.CountAsync(ct).ConfigureAwait(false);
        var kayitlar = await q.OrderBy(x => x.SirketUnvan).ThenBy(x => x.Unvan)
            .Skip(istek.Atla).Take(istek.GecerliBoyut).ToListAsync(ct).ConfigureAwait(false);
        return new Sayfa<IsyeriDurumSatiri>([.. kayitlar.Select(Donustur)], toplam, istek.GecerliSayfa, istek.GecerliBoyut);
    }

    private IQueryable<Ham> Satirlar() =>
        from w in db.Workplaces.AsNoTracking()
        join c in db.Companies on w.CompanyId equals c.Id
        join k0 in db.IsyeriSgkKimlikleri on w.Id equals k0.IsyeriId into kj
        from k in kj.DefaultIfEmpty()
        join d0 in db.SgkBaglantiDurumlari.Where(d => d.Servis == SgkServisi.Vizite) on w.Id equals d0.IsyeriId into dj
        from d in dj.DefaultIfEmpty()
        select new Ham
        {
            Id = w.Id,
            SirketId = c.Id,
            SirketUnvan = c.Unvan,
            Unvan = w.Unvan,
            SicilNo = w.SicilNo,
            Aktif = w.Aktif,
            KullaniciKoduVar = k != null && k.KullaniciAdi != null,
            EkKodVar = k != null && k.EkKullaniciKodu != null,
            IsyeriSifresiVar = k != null && k.IsyeriSifresi != null,
            SistemSifresiVar = k != null && k.SistemSifresi != null,
            ViziteSonuc = d != null ? d.SonSonuc : null,
            ViziteHataKodu = d != null ? d.SonSgkHataKodu : null,
            ViziteSonDeneme = d != null ? d.SonDenemeZamani : null,
            Kilitli = d != null && k != null && d.KilitZamani != null && k.GuncellemeZamani <= d.KilitZamani,
            RaporSayisi = db.ViziteRaporlari.Count(r => r.IsyeriId == w.Id),
        };

    private static IsyeriDurumSatiri Donustur(Ham x) =>
        new(x.Id, x.SirketId, x.SirketUnvan, x.Unvan, x.SicilNo, x.Aktif, x.KullaniciKoduVar, x.EkKodVar, x.IsyeriSifresiVar,
            x.SistemSifresiVar, x.ViziteSonuc, x.ViziteHataKodu, x.ViziteSonDeneme, x.Kilitli, x.RaporSayisi);

    private static string Etiket(BaglantiSonucu? sonuc, string? kod, Dictionary<string, string?> kodlar)
    {
        if (kod is not null)
        {
            return kodlar.TryGetValue(kod, out var m) && m is not null ? $"{kod}: {m}" : $"{kod}: SGK açıklaması tanımsız";
        }

        return sonuc switch
        {
            BaglantiSonucu.HataliKimlik => "Kullanıcı kodu, ek kod veya şifre hatalı",
            BaglantiSonucu.EksikKimlik => "Giriş bilgileri eksik",
            BaglantiSonucu.ErisimHatasi => "SGK'ya erişilemedi (ağ, zaman aşımı)",
            BaglantiSonucu.EtkinDegil => "Vizite bağlantısı yapılandırmada kapalı",
            BaglantiSonucu.SgkHatasi => "SGK hata döndürdü",
            _ => "Bilinmeyen",
        };
    }

    /// <summary>Sorgu içi ara biçim (EF yalnızca üye atamalı projeksiyonu birleştirebilir).</summary>
    private sealed class Ham
    {
        public Guid Id { get; init; }
        public Guid SirketId { get; init; }
        public string SirketUnvan { get; init; } = string.Empty;
        public string Unvan { get; init; } = string.Empty;
        public string SicilNo { get; init; } = string.Empty;
        public bool Aktif { get; init; }
        public bool KullaniciKoduVar { get; init; }
        public bool EkKodVar { get; init; }
        public bool IsyeriSifresiVar { get; init; }
        public bool SistemSifresiVar { get; init; }
        public BaglantiSonucu? ViziteSonuc { get; init; }
        public string? ViziteHataKodu { get; init; }
        public DateTimeOffset? ViziteSonDeneme { get; init; }
        public bool Kilitli { get; init; }
        public int RaporSayisi { get; init; }
    }
}
