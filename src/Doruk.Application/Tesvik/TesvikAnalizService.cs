using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Doruk.Application.Denetim;
using Doruk.Application.Kasa;
using Doruk.Application.Ortak;
using Doruk.Domain.Ortak;
using Doruk.Domain.Tesvik;
using Doruk.RuleEngine.Tesvik;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Tesvik;

public sealed record TesvikAnalizOzeti(
    Guid Id,
    string Donem,
    DateTimeOffset Zaman,
    int IsyeriSayisi,
    int PersonelSayisi,
    int TesvikliPersonel,
    int UygunSayisi,
    int KontrolBekleyen,
    decimal MevcutToplam,
    decimal OnerilenToplam,
    decimal KacirilanToplam,
    decimal BekleyenPotansiyel,
    decimal IsyeriDestekToplami,
    int SureMs);

public sealed record TesvikRaporSatiri(
    Guid Id,
    Guid PersonelId,
    string? TcKimlikNo,
    string? AdSoyad,
    Guid IsyeriId,
    string IsyeriUnvan,
    string SicilNo,
    DateOnly? IseGiris,
    int PrimGunu,
    decimal Pek,
    string? MevcutKanun,
    decimal? MevcutTutar,
    string? OnerilenKanun,
    decimal OnerilenTutar,
    decimal IlaveKazanc,
    string Durum,
    string Gerekce,
    int? KalanSureAy);

public sealed record TesvikRaporSayfasi(TesvikAnalizOzeti? Analiz, int Toplam, int Sayfa, int Boyut, IReadOnlyList<TesvikRaporSatiri> Satirlar);

public sealed record TesvikIsyeriOzeti(
    Guid IsyeriId,
    string Unvan,
    string SicilNo,
    int PersonelSayisi,
    decimal? AltiAylikOrtalama,
    int IlaveKontenjan,
    decimal MevcutToplam,
    decimal OnerilenToplam,
    decimal KacirilanToplam,
    decimal DestekToplami,
    IReadOnlyList<IsyeriDestegi> Destekler);

public sealed record RaporFiltresi(Guid? AnalizId, Guid? IsyeriId, string? Durum, bool SadeceKazanc, int Sayfa = 1, int Boyut = 100);

/// <summary>
/// En avantajlı teşvik analizi. Sisteme yüklenmiş APHB satırlarından hesaplar; SGK'ya bağlanmaz, bildirim yapmaz.
/// Sonuçlar ön değerlendirmedir: "kontrol bekliyor" satırlar eksik bilgi tamamlanmadan kazanç sayılmaz.
/// </summary>
public sealed class TesvikAnalizService(
    IDorukDbContext db,
    ITenantContext tenant,
    IGizliVeriKoruyucu koruyucu,
    MevzuatService mevzuat,
    DenetimKaydedici denetim,
    TimeProvider saat)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public async Task<TesvikAnalizOzeti> CalistirAsync(string donemMetni, CancellationToken ct)
    {
        var tenantId = tenant.GerekliTenantId;
        if (!Donem.TryParse(donemMetni, out var donem))
        {
            throw new DomainException("Dönem yyyy/aa biçiminde olmalıdır.");
        }

        var sure = Stopwatch.StartNew();
        var paket = await mevzuat.PaketAsync(ct).ConfigureAwait(false);
        var motor = new EnAvantajliTesvik(new TesvikHesaplayici(paket.Parametreler, paket.Katalog));

        var isyerleri = await db.Workplaces.AsNoTracking().Where(w => w.Aktif)
            .Select(w => new { w.Id, w.CompanyId, w.AltIsverenMi }).ToListAsync(ct).ConfigureAwait(false);
        var ids = isyerleri.Select(w => w.Id).ToList();
        var profiller = await db.IsyeriTesvikProfilleri.AsNoTracking().Where(p => ids.Contains(p.IsyeriId))
            .ToDictionaryAsync(p => p.IsyeriId, ct).ConfigureAwait(false);
        var hizmetler = await db.HizmetKayitlari.AsNoTracking().Where(h => h.Donem == donem.Sayi && ids.Contains(h.IsyeriId))
            .ToListAsync(ct).ConfigureAwait(false);
        var isyeriHizmetleri = hizmetler.ToLookup(h => h.IsyeriId);
        var personeller = await db.Personeller.AsNoTracking().Where(p => ids.Contains(p.IsyeriId))
            .ToDictionaryAsync(p => p.Id, ct).ConfigureAwait(false);

        // İşyeri × dönem sigortalı sayıları (6 aylık ortalama ve kontenjan için).
        var sayimlar = (await db.HizmetKayitlari.AsNoTracking()
                .Where(h => ids.Contains(h.IsyeriId) && h.PrimGunu > 0)
                .GroupBy(h => new { h.IsyeriId, h.Donem })
                .Select(g => new { g.Key.IsyeriId, g.Key.Donem, Sayi = g.Select(x => x.PersonelId).Distinct().Count() })
                .ToListAsync(ct).ConfigureAwait(false))
            .ToDictionary(x => (x.IsyeriId, x.Donem), x => x.Sayi);

        // Asgari ücret desteği eşiği: önceki yıl en düşük günlük PEK.
        var oncekiYilBas = ((donem.Yil - 1) * 100) + 1;
        var oncekiYilSon = ((donem.Yil - 1) * 100) + 12;
        var oncekiYil = await db.HizmetKayitlari.AsNoTracking()
            .Where(h => ids.Contains(h.IsyeriId) && h.Donem >= oncekiYilBas && h.Donem <= oncekiYilSon && h.PrimGunu > 0)
            .GroupBy(h => h.PersonelId)
            .Select(g => new { PersonelId = g.Key, EnDusuk = g.Min(x => x.Pek / x.PrimGunu) })
            .ToDictionaryAsync(x => x.PersonelId, x => x.EnDusuk, ct).ConfigureAwait(false);

        // 4447 Ek 4: işverenin (şirketin) çok tehlikeli işyerlerindeki toplam çalışanı.
        var cokTehlikeli = isyerleri
            .Where(w => profiller.TryGetValue(w.Id, out var p) && p.TehlikeSinifi == nameof(TehlikeSinifi.CokTehlikeli))
            .GroupBy(w => w.CompanyId)
            .ToDictionary(g => g.Key, g => g.Sum(w => sayimlar.GetValueOrDefault((w.Id, donem.Sayi))));

        var analiz = new TesvikAnalizi(tenantId, donem.Sayi, tenant.KullaniciId, saat.GetUtcNow());
        db.TesvikAnalizleri.Add(analiz);
        foreach (var w in isyerleri)
        {
            var satirlar = isyeriHizmetleri[w.Id].GroupBy(h => h.PersonelId).ToList();
            if (satirlar.Count == 0)
            {
                continue;
            }

            profiller.TryGetValue(w.Id, out var profil);
            decimal? Ortalama(Donem ise)
            {
                var aylar = Enumerable.Range(1, 6).Select(i => ise.Ekle(-i).Sayi).ToList();
                if (aylar.Any(a => !sayimlar.ContainsKey((w.Id, a))))
                {
                    return null;
                }

                return aylar.Average(a => (decimal)sayimlar[(w.Id, a)]);
            }

            var isyeri = IsyeriBilgisi(profil, w.AltIsverenMi, Ortalama, sayimlar.GetValueOrDefault((w.Id, donem.Sayi)),
                cokTehlikeli.TryGetValue(w.CompanyId, out var ct2) ? ct2 : null);
            var girdiler = satirlar.Select(g =>
            {
                var esas = g.OrderByDescending(x => x.Pek).First();
                var hizmet = new HizmetBilgisi(donem, Math.Min(30, g.Sum(x => x.PrimGunu)), g.Sum(x => x.Pek), esas.BelgeTuru, esas.Kanun);
                return new PersonelDonemGirdisi(PersonelBilgisi(personeller[g.Key], oncekiYil.TryGetValue(g.Key, out var e) ? e : null), hizmet);
            }).ToList();

            var sonuc = motor.Hesapla(donem, isyeri, girdiler);
            var ozet = new TesvikAnalizIsyeri(tenantId, analiz.Id, w.Id)
            {
                PersonelSayisi = girdiler.Count,
                AltiAylikOrtalama = Ortalama(donem),
                IlaveKontenjan = sonuc.IlaveIstihdamKontenjani,
                MevcutToplam = sonuc.MevcutToplam,
                OnerilenToplam = sonuc.OnerilenToplam,
                KacirilanToplam = sonuc.Personeller.Where(p => p.Durum == SonucDurumu.Uygun).Sum(p => p.IlaveKazanc),
                DestekToplami = sonuc.Destekler.Where(d => d.Durum == SonucDurumu.Uygun).Sum(d => d.Tutar),
                Destekler = JsonSerializer.Serialize(sonuc.Destekler, Json),
            };
            db.TesvikAnalizIsyerleri.Add(ozet);
            foreach (var p in sonuc.Personeller)
            {
                db.TesvikAnalizSatirlari.Add(new TesvikAnalizSatiri(tenantId, analiz.Id, w.Id, p.PersonelId)
                {
                    PrimGunu = p.PrimGunu,
                    Pek = p.Pek,
                    MevcutKanun = p.MevcutKanun,
                    MevcutTutar = p.MevcutTutar,
                    OnerilenKanun = p.OnerilenKanun,
                    OnerilenTutar = p.OnerilenTutar,
                    IlaveKazanc = p.IlaveKazanc,
                    Durum = p.Durum.ToString(),
                    Gerekce = Kirp(p.Gerekce, TesvikAnalizSatiri.GerekceMaxLength),
                    KalanSureAy = p.KalanSureAy,
                    Secenekler = JsonSerializer.Serialize(p.Secenekler, Json),
                });
            }

            analiz.IsyeriSayisi++;
            analiz.PersonelSayisi += girdiler.Count;
            analiz.TesvikliPersonel += sonuc.Personeller.Count(p => p.MevcutKanun is not null);
            analiz.UygunSayisi += sonuc.Personeller.Count(p => p.Durum == SonucDurumu.Uygun && p.IlaveKazanc > 0);
            analiz.KontrolBekleyen += sonuc.Personeller.Count(p => p.Durum == SonucDurumu.KontrolBekliyor);
            analiz.MevcutToplam += ozet.MevcutToplam;
            analiz.OnerilenToplam += ozet.OnerilenToplam;
            analiz.KacirilanToplam += ozet.KacirilanToplam;
            analiz.BekleyenPotansiyel += sonuc.Personeller.Where(p => p.Durum == SonucDurumu.KontrolBekliyor).Sum(p => p.IlaveKazanc);
            analiz.IsyeriDestekToplami += ozet.DestekToplami;
        }

        analiz.SureMs = (int)sure.ElapsedMilliseconds;
        denetim.Ekle(new DenetimOlayi("tesvik.analiz", "tesvik_analizi", analiz.Id.ToString())
        {
            Ayrinti = new { Donem = donem.ToString(), analiz.IsyeriSayisi, analiz.PersonelSayisi },
        });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Ozet(analiz);
    }

    public async Task<TesvikAnalizOzeti?> SonAsync(CancellationToken ct)
    {
        var a = await db.TesvikAnalizleri.AsNoTracking().OrderByDescending(a => a.Zaman).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return a is null ? null : Ozet(a);
    }

    public async Task<IReadOnlyList<TesvikAnalizOzeti>> GecmisAsync(CancellationToken ct) =>
        [.. (await db.TesvikAnalizleri.AsNoTracking().OrderByDescending(a => a.Zaman).Take(24).ToListAsync(ct).ConfigureAwait(false)).Select(Ozet)];

    public async Task<IReadOnlyList<TesvikIsyeriOzeti>> IsyerleriAsync(Guid? analizId, CancellationToken ct)
    {
        var id = analizId ?? (await SonAsync(ct).ConfigureAwait(false))?.Id;
        if (id is null)
        {
            return [];
        }

        var liste = await (from s in db.TesvikAnalizIsyerleri.AsNoTracking()
                           join w in db.Workplaces on s.IsyeriId equals w.Id
                           where s.AnalizId == id
                           orderby s.KacirilanToplam descending
                           select new { s, w.Unvan, w.SicilNo }).ToListAsync(ct).ConfigureAwait(false);
        return [.. liste.Select(x => new TesvikIsyeriOzeti(x.s.IsyeriId, x.Unvan, x.SicilNo, x.s.PersonelSayisi, x.s.AltiAylikOrtalama, x.s.IlaveKontenjan,
            x.s.MevcutToplam, x.s.OnerilenToplam, x.s.KacirilanToplam, x.s.DestekToplami,
            JsonSerializer.Deserialize<List<IsyeriDestegi>>(x.s.Destekler, Json) ?? []))];
    }

    public async Task<TesvikRaporSayfasi> RaporAsync(RaporFiltresi f, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(f);
        var analiz = f.AnalizId is { } aid
            ? await db.TesvikAnalizleri.AsNoTracking().FirstOrDefaultAsync(a => a.Id == aid, ct).ConfigureAwait(false) ?? throw new NotFoundException("Analiz bulunamadı.")
            : await db.TesvikAnalizleri.AsNoTracking().OrderByDescending(a => a.Zaman).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        if (analiz is null)
        {
            return new TesvikRaporSayfasi(null, 0, 1, f.Boyut, []);
        }

        var sorgu = Sorgu(analiz.Id, f);
        var toplam = await sorgu.CountAsync(ct).ConfigureAwait(false);
        var boyut = Math.Clamp(f.Boyut, 10, 500);
        var sayfa = Math.Max(1, f.Sayfa);
        var kayitlar = await sorgu.OrderByDescending(x => x.s.IlaveKazanc).ThenBy(x => x.s.Id)
            .Skip((sayfa - 1) * boyut).Take(boyut).ToListAsync(ct).ConfigureAwait(false);
        var satirlar = new List<TesvikRaporSatiri>(kayitlar.Count);
        foreach (var k in kayitlar)
        {
            satirlar.Add(await SatirAsync(k.s, k.p, k.Unvan, k.SicilNo, ct).ConfigureAwait(false));
        }

        return new TesvikRaporSayfasi(Ozet(analiz), toplam, sayfa, boyut, satirlar);
    }

    /// <summary>Raporun tamamı (CSV, Excel'de açılır). Kişisel veri içerdiği için indirme denetim kaydına yazılır.</summary>
    public async Task<byte[]> CsvAsync(RaporFiltresi f, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(f);
        var analiz = f.AnalizId is { } aid
            ? await db.TesvikAnalizleri.AsNoTracking().FirstOrDefaultAsync(a => a.Id == aid, ct).ConfigureAwait(false)
            : await db.TesvikAnalizleri.AsNoTracking().OrderByDescending(a => a.Zaman).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        if (analiz is null)
        {
            throw new NotFoundException("Henüz teşvik analizi yapılmadı.");
        }

        var kayitlar = await Sorgu(analiz.Id, f).OrderBy(x => x.SicilNo).ThenByDescending(x => x.s.IlaveKazanc).ToListAsync(ct).ConfigureAwait(false);
        var tr = CultureInfo.GetCultureInfo("tr-TR");
        var sb = new StringBuilder();
        sb.AppendLine("TCKN;Ad Soyad;İşyeri;SGK Sicili;İşe Giriş;Prim Günü;PEK;Mevcut Kanun;Önerilen Kanun;Mevcut Teşvik Tutarı;Önerilen Teşvik Tutarı;İlave Kazanç;Durum;Uygunluk Gerekçesi;Kalan Teşvik Süresi (Ay)");
        foreach (var k in kayitlar)
        {
            var s = await SatirAsync(k.s, k.p, k.Unvan, k.SicilNo, ct).ConfigureAwait(false);
            string[] h =
            [
                s.TcKimlikNo ?? string.Empty, s.AdSoyad ?? string.Empty, s.IsyeriUnvan, s.SicilNo, s.IseGiris?.ToString("dd.MM.yyyy", tr) ?? string.Empty,
                s.PrimGunu.ToString(tr), s.Pek.ToString("0.00", tr), s.MevcutKanun ?? string.Empty, s.OnerilenKanun ?? string.Empty,
                s.MevcutTutar?.ToString("0.00", tr) ?? string.Empty, s.OnerilenTutar.ToString("0.00", tr), s.IlaveKazanc.ToString("0.00", tr),
                DurumMetni(s.Durum), s.Gerekce, s.KalanSureAy?.ToString(tr) ?? string.Empty,
            ];
            sb.AppendLine(string.Join(';', h.Select(Hucre)));
        }

        await denetim.KaydetAsync(new DenetimOlayi("tesvik.rapor_indir", "tesvik_analizi", analiz.Id.ToString())
        {
            IsyeriId = f.IsyeriId,
            Ayrinti = new { Satir = kayitlar.Count },
        }, ct).ConfigureAwait(false);
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];
    }

    public async Task<string> SeceneklerAsync(Guid satirId, CancellationToken ct)
    {
        var s = await (from x in db.TesvikAnalizSatirlari.AsNoTracking()
                       join w in db.Workplaces on x.IsyeriId equals w.Id
                       where x.Id == satirId
                       select x.Secenekler).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return s ?? throw new NotFoundException("Satır bulunamadı.");
    }

    public static string DurumMetni(string durum) => durum switch
    {
        nameof(SonucDurumu.Uygun) => "Uygun",
        nameof(SonucDurumu.KontrolBekliyor) => "Kontrol bekliyor",
        _ => "Uygun değil",
    };

    private IQueryable<RaporKaydi> Sorgu(Guid analizId, RaporFiltresi f)
    {
        var q = from s in db.TesvikAnalizSatirlari.AsNoTracking()
                join w in db.Workplaces on s.IsyeriId equals w.Id
                join p in db.Personeller on s.PersonelId equals p.Id
                where s.AnalizId == analizId
                select new RaporKaydi { s = s, p = p, Unvan = w.Unvan, SicilNo = w.SicilNo };
        if (f.IsyeriId is { } i)
        {
            q = q.Where(x => x.s.IsyeriId == i);
        }

        if (!string.IsNullOrWhiteSpace(f.Durum))
        {
            q = q.Where(x => x.s.Durum == f.Durum);
        }

        if (f.SadeceKazanc)
        {
            q = q.Where(x => x.s.IlaveKazanc > 0);
        }

        return q;
    }

    private sealed class RaporKaydi
    {
#pragma warning disable IDE1006 // LINQ sorgusunda kısa adlar
        public required TesvikAnalizSatiri s { get; init; }

        public required Personel p { get; init; }
#pragma warning restore IDE1006

        public required string Unvan { get; init; }

        public required string SicilNo { get; init; }
    }

    private async Task<TesvikRaporSatiri> SatirAsync(TesvikAnalizSatiri s, Personel p, string unvan, string sicil, CancellationToken ct)
    {
        string? tc = null, ad = null;
        try
        {
            tc = await koruyucu.CozAsync(p.TenantId, $"{AphbIceAktarmaService.TcBaglami}:{p.IsyeriId:N}", p.TcKimlikNo, ct).ConfigureAwait(false);
            if (p.AdSoyad is { } a)
            {
                ad = await koruyucu.CozAsync(p.TenantId, $"{AphbIceAktarmaService.AdBaglami}:{p.IsyeriId:N}", a, ct).ConfigureAwait(false);
            }
        }
        catch (GizliVeriException)
        {
            tc ??= "*********" + p.TcSonHaneler;
        }

        return new TesvikRaporSatiri(s.Id, p.Id, tc, ad, s.IsyeriId, unvan, sicil, p.IseGiris, s.PrimGunu, s.Pek, s.MevcutKanun, s.MevcutTutar,
            s.OnerilenKanun, s.OnerilenTutar, s.IlaveKazanc, s.Durum, s.Gerekce, s.KalanSureAy);
    }

    private static TesvikAnalizOzeti Ozet(TesvikAnalizi a) => new(a.Id, Donem.Sayidan(a.Donem).ToString(), a.Zaman, a.IsyeriSayisi, a.PersonelSayisi,
        a.TesvikliPersonel, a.UygunSayisi, a.KontrolBekleyen, a.MevcutToplam, a.OnerilenToplam, a.KacirilanToplam, a.BekleyenPotansiyel,
        a.IsyeriDestekToplami, a.SureMs);

    internal static IsyeriBilgisi IsyeriBilgisi(IsyeriTesvikProfili? p, bool altIsveren, Func<Donem, decimal?> ortalama, int donemSayisi, int? cokTehlikeli) => new()
    {
        ImalatSektoru = p?.ImalatSektoru,
        Kamu = p?.Kamu,
        IhaleIsi = p?.IhaleIsi,
        AltIsveren = altIsveren,
        Borc = p is null ? BorcDurumu.Bilinmiyor : Enum.TryParse<BorcDurumu>(p.BorcDurumu, out var b) ? b : BorcDurumu.Bilinmiyor,
        KayitDisiTespit = p?.KayitDisiTespit,
        KisaVadeOrani = p?.KisaVadeOrani,
        IlkTescilTarihi = p?.IlkTescilTarihi,
        TopluIsSozlesmesi = p?.TopluIsSozlesmesi,
        LinyitTaskomuru = p?.LinyitTaskomuru,
        Tehlike = p?.TehlikeSinifi is { } t && Enum.TryParse<TehlikeSinifi>(t, out var ts) ? ts : null,
        AgirIsKazasiSon3Yil = p?.AgirIsKazasiSon3Yil,
        IsgKatipSozlesmesi = p?.IsgKatipSozlesmesi,
        Ek4Baslangic = p?.Ek4Baslangic,
        IsverenCokTehlikeliCalisan = p?.TehlikeSinifi == nameof(TehlikeSinifi.CokTehlikeli) ? cokTehlikeli : null,
        AltiAylikOrtalama = ortalama,
        DonemSigortaliSayisi = donemSayisi,
    };

    internal static PersonelBilgisi PersonelBilgisi(Personel p, decimal? oncekiYilEnDusuk) => new()
    {
        PersonelId = p.Id,
        DogumTarihi = p.DogumTarihi,
        Cinsiyet = p.Cinsiyet switch { "K" => RuleEngine.Tesvik.Cinsiyet.Kadin, "E" => RuleEngine.Tesvik.Cinsiyet.Erkek, _ => null },
        IseGiris = p.IseGiris,
        IstenCikis = p.IstenCikis,
        Engelli = p.Engelli,
        OncekiAltiAyIssiz = p.OncekiAltiAyIssiz,
        IskurKayitli = p.IskurKayitli,
        Belge = p.MeslekiBelge is { } m && Enum.TryParse<MeslekiBelge>(m, out var mb) ? mb : null,
        SosyalYardimHanesi = p.SosyalYardimHanesi,
        Kapsam2828 = p.Kapsam2828,
        ArgePersoneli = p.ArgePersoneli,
        OncekiYilEnDusukGunlukPek = oncekiYilEnDusuk,
    };

    private static string Kirp(string s, int max) => s.Length <= max ? s : s[..max];

    private static string Hucre(string s) => s.Contains(';', StringComparison.Ordinal) || s.Contains('"', StringComparison.Ordinal) || s.Contains('\n', StringComparison.Ordinal)
        ? "\"" + s.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
        : s;
}
