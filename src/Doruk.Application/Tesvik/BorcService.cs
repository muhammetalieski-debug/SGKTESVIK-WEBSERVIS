using Doruk.Application.Denetim;
using Doruk.Application.IceAktarma;
using Doruk.Application.Kullanicilar;
using Doruk.Application.Ortak;
using Doruk.Domain.Kullanicilar;
using Doruk.Domain.Ortak;
using Doruk.Domain.Tesvik;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Tesvik;

public sealed record BorcDto(
    Guid Id,
    Guid IsyeriId,
    string IsyeriUnvan,
    string SicilNo,
    bool AltIsveren,
    string AnaIsverenAnahtari,
    string Tur,
    int? Donem,
    decimal Tutar,
    DateOnly Vade,
    bool Yapilandirildi,
    DateOnly? OdemeTarihi,
    string Durum,
    string? Aciklama,
    string Kaynak);

public sealed record BorcKaydet(Guid IsyeriId, string Tur, decimal Tutar, DateOnly Vade, int? Donem, bool Yapilandirildi, DateOnly? OdemeTarihi, string? Aciklama);

/// <summary>Ana işveren (sicilin ilk 23 hanesi) ve ona bağlı alt işverenlerin borç toplamı.</summary>
public sealed record BorcOzetSatiri(
    string AnaIsverenAnahtari,
    string AnaIsverenUnvan,
    string SirketUnvan,
    int IsyeriSayisi,
    int AltIsverenSayisi,
    decimal AcikToplam,
    decimal VadesiGecen,
    decimal Yapilandirilan,
    decimal AltIsverenAcik,
    int AcikKayit);

public sealed record BorcOzeti(decimal AcikToplam, decimal VadesiGecen, decimal Yapilandirilan, decimal AltIsverenAcik, int AcikKayit, IReadOnlyList<BorcOzetSatiri> Satirlar);

public sealed record BorcIceAktarmaSonucu(bool Kaydedildi, int SatirSayisi, int HataliSatir, decimal Toplam, IReadOnlyList<AphbHata> Hatalar);

/// <summary>
/// SGK prim borcu takibi (ana işveren + alt işverenler). Kayıtlar kullanıcı tarafından elle veya Excel'den girilir;
/// SGK'dan canlı borç sorgusu YOKTUR (İşveren Sistemi / e-Bildirge incelemesi yapılmadı) ve tutarlar SGK'dan
/// DOĞRULANMADI. Ana işveren eşlemesi sicil numarasının ilk 23 hanesiyle yapılır (son 3 hane alt işveren numarası).
/// </summary>
public sealed class BorcService(
    IDorukDbContext db,
    ITenantContext tenant,
    IsyeriYetkiService yetki,
    DenetimKaydedici denetim,
    TimeProvider saat)
{
    public const string Acik = "Acik";
    public const string VadesiGecti = "VadesiGecti";
    public const string Yapilandirilmis = "Yapilandirildi";
    public const string Odendi = "Odendi";
    private const int AzamiHata = 200;

    public static readonly string[] Basliklar = ["İşyeri Sicil No", "Borç Türü", "Dönem", "Tutar", "Vade", "Yapılandırıldı", "Ödeme Tarihi", "Açıklama"];

    private static readonly TimeZoneInfo Turkiye = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    public static string AnaIsverenAnahtari(string sicil) => sicil.Length >= 23 ? sicil[..23] : sicil;

    public static byte[] Sablon()
    {
        var metin = string.Join(';', Basliklar) + "\r\n"
            + "2 1234 01 01 1234567 034 01 99 000;Prim;2026/10;15.250,40;30.11.2026;Hayır;;Örnek satır: silin\r\n";
        return [.. System.Text.Encoding.UTF8.GetPreamble(), .. System.Text.Encoding.UTF8.GetBytes(metin)];
    }

    public async Task<IReadOnlyList<BorcDto>> ListeleAsync(Guid? isyeriId, bool sadeceAcik, CancellationToken ct)
    {
        var bugun = Bugun();
        var satirlar = await (from b in db.SgkBorclari.AsNoTracking()
                              join w in db.Workplaces.AsNoTracking() on b.IsyeriId equals w.Id
                              where (isyeriId == null || b.IsyeriId == isyeriId) && (!sadeceAcik || b.OdemeTarihi == null)
                              orderby b.Vade descending
                              select new { b, w.Unvan, w.SicilNo, w.AltIsverenMi })
            .Take(5000).ToListAsync(ct).ConfigureAwait(false);
        return [.. satirlar.Select(x => Dto(x.b, x.Unvan, x.SicilNo, x.AltIsverenMi, bugun))];
    }

    public async Task<BorcOzeti> OzetAsync(CancellationToken ct)
    {
        var bugun = Bugun();
        var isyerleri = await (from w in db.Workplaces.AsNoTracking()
                               join c in db.Companies.AsNoTracking() on w.CompanyId equals c.Id
                               select new { w.Id, w.SicilNo, w.Unvan, w.AltIsverenMi, Sirket = c.Unvan }).ToListAsync(ct).ConfigureAwait(false);
        var ids = isyerleri.Select(w => w.Id).ToList();
        var acik = await db.SgkBorclari.AsNoTracking().Where(b => b.OdemeTarihi == null && ids.Contains(b.IsyeriId))
            .ToListAsync(ct).ConfigureAwait(false);
        var borclar = acik.ToLookup(b => b.IsyeriId);

        var satirlar = new List<BorcOzetSatiri>();
        foreach (var g in isyerleri.GroupBy(w => AnaIsverenAnahtari(w.SicilNo)))
        {
            var kayitlar = g.SelectMany(w => borclar[w.Id].Select(b => (b, w.AltIsverenMi))).ToList();
            if (kayitlar.Count == 0)
            {
                continue;
            }

            var ana = g.FirstOrDefault(w => !w.AltIsverenMi);
            satirlar.Add(new BorcOzetSatiri(
                g.Key,
                ana?.Unvan ?? "(ana işveren kayıtlı değil)",
                (ana ?? g.First()).Sirket,
                g.Count(),
                g.Count(w => w.AltIsverenMi),
                kayitlar.Sum(k => k.b.Tutar),
                kayitlar.Where(k => !k.b.Yapilandirildi && k.b.Vade < bugun).Sum(k => k.b.Tutar),
                kayitlar.Where(k => k.b.Yapilandirildi).Sum(k => k.b.Tutar),
                kayitlar.Where(k => k.AltIsverenMi).Sum(k => k.b.Tutar),
                kayitlar.Count));
        }

        satirlar = [.. satirlar.OrderByDescending(s => s.VadesiGecen).ThenByDescending(s => s.AcikToplam)];
        return new BorcOzeti(
            satirlar.Sum(s => s.AcikToplam),
            satirlar.Sum(s => s.VadesiGecen),
            satirlar.Sum(s => s.Yapilandirilan),
            satirlar.Sum(s => s.AltIsverenAcik),
            satirlar.Sum(s => s.AcikKayit),
            satirlar);
    }

    public async Task<BorcDto> EkleAsync(BorcKaydet k, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(k);
        await yetki.GerekliAsync(k.IsyeriId, IsyeriIzni.Yazma, ct).ConfigureAwait(false);
        var simdi = saat.GetUtcNow();
        var borc = new SgkBorcKaydi(tenant.GerekliTenantId, k.IsyeriId, k.Tur, k.Tutar, k.Vade, "ELLE", tenant.KullaniciId, simdi);
        borc.Guncelle(k.Tur, k.Tutar, k.Vade, k.Donem, k.Yapilandirildi, k.OdemeTarihi, k.Aciklama, simdi);
        db.SgkBorclari.Add(borc);
        denetim.Ekle(new DenetimOlayi("tesvik.borc_ekle", "sgk_borc", borc.Id.ToString()) { IsyeriId = k.IsyeriId, Ayrinti = new { k.Tur, k.Tutar } });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return await GetirAsync(borc.Id, ct).ConfigureAwait(false);
    }

    public async Task<BorcDto> GuncelleAsync(Guid id, BorcKaydet k, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(k);
        var borc = await BulAsync(id, ct).ConfigureAwait(false);
        if (borc.IsyeriId != k.IsyeriId)
        {
            throw new DomainException("Borcun işyeri değiştirilemez; kaydı silip doğru işyerine yeniden girin.");
        }

        borc.Guncelle(k.Tur, k.Tutar, k.Vade, k.Donem, k.Yapilandirildi, k.OdemeTarihi, k.Aciklama, saat.GetUtcNow());
        denetim.Ekle(new DenetimOlayi("tesvik.borc_guncelle", "sgk_borc", id.ToString())
        {
            IsyeriId = borc.IsyeriId,
            Ayrinti = new { k.Tur, k.Tutar, Odendi = k.OdemeTarihi is not null },
        });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return await GetirAsync(id, ct).ConfigureAwait(false);
    }

    public async Task SilAsync(Guid id, CancellationToken ct)
    {
        var borc = await BulAsync(id, ct).ConfigureAwait(false);
        db.SgkBorclari.Remove(borc);
        denetim.Ekle(new DenetimOlayi("tesvik.borc_sil", "sgk_borc", id.ToString()) { IsyeriId = borc.IsyeriId });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Excel/CSV'den borç satırları. <paramref name="kaydet"/>=false önizler; true yalnızca hiç hata yoksa kaydeder.</summary>
    public async Task<BorcIceAktarmaSonucu> IceAktarAsync(Stream dosya, string dosyaAdi, bool kaydet, CancellationToken ct)
    {
        var tablo = TabloOkuyucu.Oku(dosya, dosyaAdi, 20_000);
        if (tablo.Count == 0)
        {
            throw new DomainException("Dosyada satır yok.");
        }

        var sutun = Sutunlar(tablo[0]);
        var isyerleri = await db.Workplaces.AsNoTracking().Select(w => new { w.Id, w.SicilNo }).ToDictionaryAsync(w => w.SicilNo, w => w.Id, ct)
            .ConfigureAwait(false);
        var tenantId = tenant.GerekliTenantId;
        var simdi = saat.GetUtcNow();
        var hatalar = new List<AphbHata>();
        var yeniler = new List<SgkBorcKaydi>();
        var yazilabilir = new Dictionary<Guid, bool>();
        var hataliSatir = 0;
        var satirSayisi = 0;
        for (var i = 1; i < tablo.Count; i++)
        {
            var r = tablo[i];
            string? Al(string ad) => sutun.TryGetValue(ad, out var s) && s < r.Length && !string.IsNullOrWhiteSpace(r[s]) ? r[s].Trim() : null;
            if (r.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            satirSayisi++;
            var satirHata = new List<string>();
            var sicil = new string((Al("sicil") ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
            Guid isyeriId = default;
            if (!isyerleri.TryGetValue(sicil, out isyeriId))
            {
                satirHata.Add("Sicil numarası kayıtlı bir işyerinde bulunamadı (veya bu işyerinde yetkiniz yok).");
            }
            else
            {
                if (!yazilabilir.TryGetValue(isyeriId, out var izinli))
                {
                    izinli = (await yetki.IzinleriAsync(isyeriId, ct).ConfigureAwait(false)).HasFlag(IsyeriIzni.Yazma);
                    yazilabilir[isyeriId] = izinli;
                }

                if (!izinli)
                {
                    satirHata.Add("Bu işyerinde yazma yetkiniz yok.");
                }
            }

            var tur = TurOku(Al("tur"));
            if (tur is null)
            {
                satirHata.Add($"Borç türü şunlardan biri olmalıdır: {string.Join(", ", SgkBorcKaydi.Turler)}.");
            }

            var tutar = AphbIceAktarmaService.Ondalik(Al("tutar"));
            if (tutar is null or <= 0)
            {
                satirHata.Add("Tutar okunamadı veya sıfır.");
            }

            var vade = Al("vade") is { } v ? AphbIceAktarmaService.TarihCoz(v) : null;
            if (vade is null)
            {
                satirHata.Add("Vade tarihi okunamadı (gg.aa.yyyy).");
            }

            int? donem = null;
            if (Al("donem") is { } dm)
            {
                if (Doruk.RuleEngine.Tesvik.Donem.TryParse(dm, out var d))
                {
                    donem = d.Sayi;
                }
                else
                {
                    satirHata.Add("Dönem yyyy/aa biçiminde olmalıdır.");
                }
            }

            DateOnly? odeme = null;
            if (Al("odeme") is { } o)
            {
                odeme = AphbIceAktarmaService.TarihCoz(o);
                if (odeme is null)
                {
                    satirHata.Add("Ödeme tarihi okunamadı.");
                }
            }

            var yapilandirma = Al("yapilandirma") is { } y && AphbIceAktarmaService.Normalize(y) is "evet" or "e" or "1" or "var" or "x";
            if (satirHata.Count == 0)
            {
                try
                {
                    var b = new SgkBorcKaydi(tenantId, isyeriId, tur!, tutar!.Value, vade!.Value, "EXCEL", tenant.KullaniciId, simdi);
                    b.Guncelle(tur!, tutar.Value, vade.Value, donem, yapilandirma, odeme, Al("aciklama"), simdi);
                    yeniler.Add(b);
                }
                catch (DomainException e)
                {
                    satirHata.Add(e.Message);
                }
            }

            if (satirHata.Count > 0)
            {
                hataliSatir++;
                if (hatalar.Count < AzamiHata)
                {
                    hatalar.Add(new AphbHata(i + 1, string.Join(" ", satirHata)));
                }
            }
        }

        var kaydedildi = false;
        if (kaydet && hataliSatir == 0 && yeniler.Count > 0)
        {
            db.SgkBorclari.AddRange(yeniler);
            denetim.Ekle(new DenetimOlayi("tesvik.borc_ice_aktar", "sgk_borc") { Ayrinti = new { Satir = yeniler.Count, Toplam = yeniler.Sum(b => b.Tutar) } });
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            kaydedildi = true;
        }

        return new BorcIceAktarmaSonucu(kaydedildi, satirSayisi, hataliSatir, yeniler.Sum(b => b.Tutar), hatalar);
    }

    private static Dictionary<string, int> Sutunlar(string[] baslik)
    {
        var esleme = new (string Alan, string[] Adlar)[]
        {
            ("sicil", ["İşyeri Sicil No", "Sicil No", "İşyeri Sicil Numarası"]),
            ("tur", ["Borç Türü", "Tür", "Borç Tipi"]),
            ("donem", ["Dönem", "Borç Dönemi", "Yıl/Ay"]),
            ("tutar", ["Tutar", "Borç Tutarı", "Toplam Borç", "Anapara"]),
            ("vade", ["Vade", "Vade Tarihi", "Son Ödeme Tarihi"]),
            ("yapilandirma", ["Yapılandırıldı", "Yapılandırma", "Taksitli"]),
            ("odeme", ["Ödeme Tarihi", "Ödendi"]),
            ("aciklama", ["Açıklama", "Not"]),
        };
        var sonuc = new Dictionary<string, int>();
        for (var i = 0; i < baslik.Length; i++)
        {
            var n = AphbIceAktarmaService.Normalize(baslik[i] ?? string.Empty);
            foreach (var (alan, adlar) in esleme)
            {
                if (!sonuc.ContainsKey(alan) && adlar.Any(a => AphbIceAktarmaService.Normalize(a) == n))
                {
                    sonuc[alan] = i;
                }
            }
        }

        foreach (var zorunlu in new[] { "sicil", "tur", "tutar", "vade" })
        {
            if (!sonuc.ContainsKey(zorunlu))
            {
                throw new DomainException($"Zorunlu sütunlar: İşyeri Sicil No, Borç Türü, Tutar, Vade. Şablonu indirip kullanın.");
            }
        }

        return sonuc;
    }

    private static string? TurOku(string? s)
    {
        if (s is null)
        {
            return null;
        }

        var n = AphbIceAktarmaService.Normalize(s);
        return n switch
        {
            "prim" or "primborcu" or "sigortaprimi" => "Prim",
            "issizlikprimi" or "issizlik" or "issizliksigortasi" => "IssizlikPrimi",
            "gecikmecezasi" or "gecikmezammi" or "gecikme" => "GecikmeCezasi",
            "idariparacezasi" or "ipc" or "idari" => "IdariParaCezasi",
            "diger" => "Diger",
            _ => null,
        };
    }

    private async Task<BorcDto> GetirAsync(Guid id, CancellationToken ct)
    {
        var x = await (from b in db.SgkBorclari.AsNoTracking()
                       join w in db.Workplaces.AsNoTracking() on b.IsyeriId equals w.Id
                       where b.Id == id
                       select new { b, w.Unvan, w.SicilNo, w.AltIsverenMi }).FirstAsync(ct).ConfigureAwait(false);
        return Dto(x.b, x.Unvan, x.SicilNo, x.AltIsverenMi, Bugun());
    }

    private async Task<SgkBorcKaydi> BulAsync(Guid id, CancellationToken ct)
    {
        var borc = await (from b in db.SgkBorclari
                          join w in db.Workplaces on b.IsyeriId equals w.Id
                          where b.Id == id
                          select b).FirstOrDefaultAsync(ct).ConfigureAwait(false) ?? throw new NotFoundException("Borç kaydı bulunamadı.");
        await yetki.GerekliAsync(borc.IsyeriId, IsyeriIzni.Yazma, ct).ConfigureAwait(false);
        return borc;
    }

    private DateOnly Bugun() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(saat.GetUtcNow(), Turkiye).DateTime);

    private static BorcDto Dto(SgkBorcKaydi b, string unvan, string sicil, bool alt, DateOnly bugun)
    {
        var durum = b.OdemeTarihi is not null ? Odendi : b.Yapilandirildi ? Yapilandirilmis : b.Vade < bugun ? VadesiGecti : Acik;
        return new BorcDto(b.Id, b.IsyeriId, unvan, sicil, alt, AnaIsverenAnahtari(sicil), b.Tur, b.Donem, b.Tutar, b.Vade, b.Yapilandirildi,
            b.OdemeTarihi, durum, b.Aciklama, b.Kaynak);
    }
}
