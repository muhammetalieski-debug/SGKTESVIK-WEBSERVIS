using Doruk.Application.Denetim;
using Doruk.Application.IceAktarma;
using Doruk.Application.Kasa;
using Doruk.Application.Ortak;
using Doruk.Domain.Ortak;
using Doruk.RuleEngine.Tesvik;
using Microsoft.EntityFrameworkCore;
using static Doruk.Application.IceAktarma.XlsxYazici;

namespace Doruk.Application.Tesvik;

/// <summary>Hizmet listesi Excel aktarımı filtresi. Dönemler "YYYY/AA" biçiminde.</summary>
public sealed record HizmetAktarmaFiltresi(string Baslangic, string Bitis, Guid? SirketId, Guid? IsyeriId, bool AltIsverenDahil = true);

/// <summary>
/// Sisteme yüklenmiş hizmet listesi (MUHSGK) satırlarını dönem aralığıyla, ana işveren ve alt işverenler (taşeronlar) dahil
/// düzenli bir Excel dosyasına aktarır: Bilgi, Özet (işyeri × dönem) ve Hizmet listesi sayfaları. SGK'ya bağlanmaz;
/// yalnızca kullanıcının görme yetkisi olan işyerleri yazılır. Kişisel veri içerdiği için her indirme denetim kaydına yazılır.
/// </summary>
public sealed class HizmetListesiAktarmaService(IDorukDbContext db, ITenantContext tenant, IGizliVeriKoruyucu koruyucu, DenetimKaydedici denetim, TimeProvider saat)
{
    /// <summary>Tek dosyada en fazla 15 yıl (180 dönem).</summary>
    public const int AzamiDonem = 180;

    private static readonly string[] OzetBasliklari =
        ["Şirket", "İşyeri", "SGK Sicil No", "Alt İşveren", "Dönem", "Personel", "Toplam Prim Günü", "Toplam PEK", "Teşvikli Satır"];

    private static readonly string[] HizmetBasliklari =
        ["Şirket", "İşyeri", "SGK Sicil No", "Alt İşveren", "Dönem", "TC Kimlik No", "Ad Soyad", "Belge Türü", "Kanun No", "Prim Günü", "PEK",
         "İşe Giriş", "İşten Çıkış", "Eksik Gün Nedeni", "Kaynak"];

    public static (Donem Ilk, Donem Son) Aralik(HizmetAktarmaFiltresi f)
    {
        ArgumentNullException.ThrowIfNull(f);
        if (!Donem.TryParse(f.Baslangic, out var ilk) || !Donem.TryParse(f.Bitis, out var son))
        {
            throw new DomainException("Dönem 'YYYY/AA' biçiminde olmalıdır (ör. 2017/01).");
        }

        if (son.Sayi < ilk.Sayi)
        {
            throw new DomainException("Bitiş dönemi başlangıçtan önce olamaz.");
        }

        if (son.AyFarki(ilk) + 1 > AzamiDonem)
        {
            throw new DomainException($"Tek dosyada en fazla {AzamiDonem} dönem (15 yıl) aktarılabilir.");
        }

        return (ilk, son);
    }

    /// <summary>Excel dosyasını <paramref name="cikti"/> akışına yazar; yazılan hizmet satırı sayısını döner.</summary>
    public async Task<int> XlsxAsync(HizmetAktarmaFiltresi f, Stream cikti, CancellationToken ct)
    {
        var (ilk, son) = Aralik(f);
        var tenantId = tenant.TenantId ?? throw new ForbiddenException("Bu işlem için bir firmaya bağlı olmalısınız.");

        // Workplaces sorgu filtresi kullanıcının görme yetkisi olmayan işyerlerini zaten dışarıda bırakır.
        var isyerleri = await (from w in db.Workplaces.AsNoTracking()
                               join c in db.Companies.AsNoTracking() on w.CompanyId equals c.Id
                               where (f.SirketId == null || w.CompanyId == f.SirketId)
                                     && (f.IsyeriId == null || w.Id == f.IsyeriId)
                                     && (f.AltIsverenDahil || !w.AltIsverenMi)
                               select new IsyeriSatiri(w.Id, c.Unvan, w.Unvan, w.SicilNo, w.AltIsverenMi))
            .ToListAsync(ct).ConfigureAwait(false);
        var isyeriSozlugu = isyerleri.ToDictionary(i => i.Id);
        var idler = isyerleri.Select(i => i.Id).ToList();

        var ozet = await db.HizmetKayitlari.AsNoTracking()
            .Where(h => idler.Contains(h.IsyeriId) && h.Donem >= ilk.Sayi && h.Donem <= son.Sayi)
            .GroupBy(h => new { h.IsyeriId, h.Donem })
            .Select(g => new
            {
                g.Key.IsyeriId,
                g.Key.Donem,
                Personel = g.Select(h => h.PersonelId).Distinct().Count(),
                Gun = g.Sum(h => h.PrimGunu),
                Pek = g.Sum(h => h.Pek),
                Tesvikli = g.Count(h => h.Kanun != "00000"),
            })
            .ToListAsync(ct).ConfigureAwait(false);

        using var x = new XlsxYazici(cikti);
        x.SayfaAc("Bilgi", ["Alan", "Değer"], [28, 90]);
        Bilgi(x, "Dönem aralığı", $"{ilk} – {son}");
        Bilgi(x, "Alt işverenler (taşeronlar)", f.AltIsverenDahil ? "Dahil" : "Hariç");
        Bilgi(x, "İşyeri sayısı", isyerleri.Count.ToString(Tr));
        Bilgi(x, "Oluşturma zamanı (UTC)", saat.GetUtcNow().ToString("dd.MM.yyyy HH:mm", Tr));
        Bilgi(x, "Kaynak", "Sisteme yüklenen hizmet listeleri (MUHSGK / bordro). SGK'dan canlı çekilmemiştir.");
        Bilgi(x, "Tahakkuk", "e-Bildirge V2 bağlantısı canlı doğrulandıktan sonra bu dosyaya eklenecek (henüz yok).");
        Bilgi(x, "Uyarı", "Kişisel veri içerir (KVKK). Yetkisiz kişilerle paylaşmayın.");

        x.SayfaAc("Özet", OzetBasliklari, [34, 28, 30, 11, 9, 10, 16, 18, 13]);
        foreach (var o in ozet.OrderBy(o => isyeriSozlugu[o.IsyeriId].Sicil, StringComparer.Ordinal).ThenBy(o => o.Donem))
        {
            var i = isyeriSozlugu[o.IsyeriId];
            x.SatirBaslat();
            IsyeriHucreleri(x, i);
            x.Metin(Donem.Sayidan(o.Donem).ToString());
            x.Sayi(o.Personel, Bicim.Tamsayi);
            x.Sayi(o.Gun, Bicim.Tamsayi);
            x.Sayi(o.Pek);
            x.Sayi(o.Tesvikli, Bicim.Tamsayi);
            x.SatirBitir();
        }

        var kisiler = new Dictionary<Guid, (string Tc, string? Ad)>();
        var toplam = 0;
        var parca = 1;
        x.SayfaAc("Hizmet listesi", HizmetBasliklari, Genislikler);
        var satirlar = from h in db.HizmetKayitlari.AsNoTracking()
                       join p in db.Personeller.AsNoTracking() on h.PersonelId equals p.Id
                       join w in db.Workplaces.AsNoTracking() on h.IsyeriId equals w.Id
                       where idler.Contains(h.IsyeriId) && h.Donem >= ilk.Sayi && h.Donem <= son.Sayi
                       orderby w.SicilNo, h.Donem, p.TcSonHaneler, h.BelgeTuru
                       select new { h, p };
        await foreach (var s in satirlar.AsAsyncEnumerable().WithCancellation(ct).ConfigureAwait(false))
        {
            if (x.VeriSatiri >= AzamiSatir)
            {
                x.SayfaAc($"Hizmet listesi {++parca}", HizmetBasliklari, Genislikler);
            }

            if (!kisiler.TryGetValue(s.p.Id, out var kisi))
            {
                kisi = await KisiAsync(tenantId, s.p.IsyeriId, s.p.TcKimlikNo, s.p.AdSoyad, s.p.TcSonHaneler, ct).ConfigureAwait(false);
                kisiler[s.p.Id] = kisi;
            }

            var i = isyeriSozlugu[s.h.IsyeriId];
            x.SatirBaslat();
            IsyeriHucreleri(x, i);
            x.Metin(Donem.Sayidan(s.h.Donem).ToString());
            x.Metin(kisi.Tc);
            x.Metin(kisi.Ad);
            x.Metin(s.h.BelgeTuru);
            x.Metin(s.h.Kanun);
            x.Sayi(s.h.PrimGunu, Bicim.Tamsayi);
            x.Sayi(s.h.Pek);
            x.Metin(s.p.IseGiris?.ToString("dd.MM.yyyy", Tr));
            x.Metin(s.p.IstenCikis?.ToString("dd.MM.yyyy", Tr));
            x.Metin(s.h.EksikGunNedeni);
            x.Metin(s.h.Kaynak);
            x.SatirBitir();
            toplam++;
        }

        x.Bitir();
        await denetim.KaydetAsync(new DenetimOlayi("tesvik.hizmet_listesi_indir", "hizmet_listesi", $"{ilk.Sayi}-{son.Sayi}")
        {
            IsyeriId = f.IsyeriId,
            Ayrinti = new { Isyeri = isyerleri.Count, Satir = toplam, f.AltIsverenDahil, f.SirketId },
        }, ct).ConfigureAwait(false);
        return toplam;
    }

    private static readonly System.Globalization.CultureInfo Tr = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");

    private static readonly double[] Genislikler = [30, 26, 30, 11, 9, 14, 26, 10, 10, 10, 14, 11, 11, 12, 12];

    private sealed record IsyeriSatiri(Guid Id, string Sirket, string Unvan, string Sicil, bool AltIsveren);

    private static void Bilgi(XlsxYazici x, string alan, string deger)
    {
        x.SatirBaslat();
        x.Metin(alan, Bicim.Baslik);
        x.Metin(deger);
        x.SatirBitir();
    }

    private static void IsyeriHucreleri(XlsxYazici x, IsyeriSatiri i)
    {
        x.Metin(i.Sirket);
        x.Metin(i.Unvan);
        x.Metin(i.Sicil);
        x.Metin(i.AltIsveren ? "Evet" : "Hayır");
    }

    private async Task<(string Tc, string? Ad)> KisiAsync(Guid tenantId, Guid isyeriId, byte[] tc, byte[]? ad, string sonHaneler, CancellationToken ct)
    {
        try
        {
            var t = await koruyucu.CozAsync(tenantId, $"{AphbIceAktarmaService.TcBaglami}:{isyeriId:N}", tc, ct).ConfigureAwait(false);
            var a = ad is null ? null : await koruyucu.CozAsync(tenantId, $"{AphbIceAktarmaService.AdBaglami}:{isyeriId:N}", ad, ct).ConfigureAwait(false);
            return (t, a);
        }
        catch (GizliVeriException)
        {
            return ("*********" + sonHaneler, null);
        }
    }
}
