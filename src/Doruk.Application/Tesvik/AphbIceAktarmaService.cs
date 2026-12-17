using System.Globalization;
using System.Text;
using Doruk.Application.Denetim;
using Doruk.Application.IceAktarma;
using Doruk.Application.Kasa;
using Doruk.Application.Kullanicilar;
using Doruk.Application.Ortak;
using Doruk.Domain.Isyerleri;
using Doruk.Domain.Kullanicilar;
using Doruk.Domain.Ortak;
using Doruk.Domain.Tesvik;
using Doruk.RuleEngine.Tesvik;
using Microsoft.EntityFrameworkCore;

namespace Doruk.Application.Tesvik;

public sealed record AphbHata(int SatirNo, string Mesaj);

public sealed record AphbIceAktarmaSonucu(
    bool Kaydedildi,
    int SatirSayisi,
    int HataliSatir,
    int IsyeriSayisi,
    int PersonelSayisi,
    int YeniPersonel,
    int YeniHizmet,
    int GuncellenenHizmet,
    IReadOnlyList<string> Donemler,
    IReadOnlyList<AphbHata> Hatalar);

/// <summary>
/// Aylık prim ve hizmet belgesi (APHB) / hizmet listesi satırlarını dosyadan alır. Dosyayı kullanıcı SGK'dan kendisi
/// indirir veya bordro programından üretir; DORUK SGK'ya bağlanmaz. TC kimlik numarası ve ad soyad okunur okunmaz
/// şifrelenir, dosya saklanmaz. Kayıt yalnızca hiçbir satırda hata yoksa ve tek işlemde yapılır.
/// <para>
/// SGK e-Bildirge'nin indirilen dosya biçimi DOĞRULANMADI: sütunlar başlık adıyla (Türkçe karakter ve büyük/küçük harf
/// duyarsız, eş anlamlılarla) eşlenir; şablon <see cref="Sablon"/> ile indirilebilir.
/// </para>
/// </summary>
public sealed class AphbIceAktarmaService(
    IDorukDbContext db,
    ITenantContext tenant,
    IGizliVeriKoruyucu koruyucu,
    IsyeriYetkiService yetki,
    DenetimKaydedici denetim,
    TimeProvider saat)
{
    public const string TcBaglami = "personel.tc";
    public const string AdBaglami = "personel.ad";
    private const int AzamiHata = 200;

    private enum Alan
    {
        Sicil, Donem, Yil, Ay, Tc, Ad, Soyad, AdSoyad, BelgeTuru, Kanun, Gun, Pek, Ucret, Ikramiye, IseGiris, IstenCikis, EksikGun,
        Dogum, Cinsiyet, Engelli, Issiz, Iskur, Belge, SosyalYardim, K2828, Arge,
    }

    private static readonly (Alan Alan, string[] Adlar)[] Esleme =
    [
        (Alan.Sicil, ["İşyeri Sicil No", "Sicil No", "İşyeri Sicil Numarası", "İşyeri Sicili"]),
        (Alan.Donem, ["Dönem", "Yıl/Ay", "Hizmet Dönemi", "Dönem (Yıl/Ay)"]),
        (Alan.Yil, ["Yıl"]),
        (Alan.Ay, ["Ay"]),
        (Alan.Tc, ["TC Kimlik No", "TCKN", "TC No", "T.C. Kimlik No", "Sosyal Güvenlik No", "Sigortalı Sicil No", "Kimlik No"]),
        (Alan.Ad, ["Ad", "Adı"]),
        (Alan.Soyad, ["Soyad", "Soyadı"]),
        (Alan.AdSoyad, ["Ad Soyad", "Adı Soyadı"]),
        (Alan.BelgeTuru, ["Belge Türü", "Belge Turu", "Belge"]),
        (Alan.Kanun, ["Kanun No", "Kanun", "Kanun Numarası"]),
        (Alan.Gun, ["Prim Günü", "Gün", "Prim Ödeme Günü", "Gün Sayısı", "Prim Gün Sayısı"]),
        (Alan.Pek, ["PEK", "Prime Esas Kazanç", "Prime Esas Kazanç Tutarı", "SPEK"]),
        (Alan.Ucret, ["Ücret", "Hak Edilen Ücret"]),
        (Alan.Ikramiye, ["İkramiye", "Prim İkramiye", "Prim İkramiye ve Benzeri"]),
        (Alan.IseGiris, ["İşe Giriş", "İşe Giriş Tarihi", "Giriş Tarihi", "Giriş Günü"]),
        (Alan.IstenCikis, ["İşten Çıkış", "İşten Çıkış Tarihi", "Çıkış Tarihi", "Çıkış Günü"]),
        (Alan.EksikGun, ["Eksik Gün Nedeni", "Eksik Gün Kodu"]),
        (Alan.Dogum, ["Doğum Tarihi"]),
        (Alan.Cinsiyet, ["Cinsiyet"]),
        (Alan.Engelli, ["Engelli"]),
        (Alan.Issiz, ["Önceki 6 Ay İşsiz", "6 Ay İşsiz"]),
        (Alan.Iskur, ["İŞKUR Kayıtlı", "İşkur Kaydı"]),
        (Alan.Belge, ["Mesleki Belge"]),
        (Alan.SosyalYardim, ["Sosyal Yardım Hanesi", "Sosyal Yardım"]),
        (Alan.K2828, ["2828 Kapsamı", "2828"]),
        (Alan.Arge, ["Ar-Ge Personeli", "Arge Personeli", "Ar-Ge"]),
    ];

    public static readonly string[] SablonBasliklari =
    [
        "İşyeri Sicil No", "Dönem", "TC Kimlik No", "Ad", "Soyad", "Belge Türü", "Kanun No", "Prim Günü", "PEK", "İşe Giriş", "İşten Çıkış",
        "Eksik Gün Nedeni", "Doğum Tarihi", "Cinsiyet", "Engelli", "Önceki 6 Ay İşsiz", "İŞKUR Kayıtlı", "Mesleki Belge",
        "Sosyal Yardım Hanesi", "2828 Kapsamı", "Ar-Ge Personeli",
    ];

    public static byte[] Sablon()
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(';', SablonBasliklari));
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];
    }

    private sealed record Satir(
        int No, Guid IsyeriId, int Donem, string Tc, string? AdSoyad, string BelgeTuru, string Kanun, int Gun, decimal Pek,
        DateOnly? IseGiris, DateOnly? IstenCikis, string? EksikGun, PersonelBilgileri Bilgi);

    private sealed record PersonelBilgileri(
        DateOnly? Dogum, string? Cinsiyet, bool? Engelli, bool? Issiz, bool? Iskur, string? Belge, bool? SosyalYardim, bool? K2828, bool? Arge);

    public async Task<AphbIceAktarmaSonucu> IceAktarAsync(Stream dosya, string dosyaAdi, Guid? isyeriId, bool kaydet, CancellationToken ct)
    {
        var tenantId = tenant.GerekliTenantId;
        var tablo = TabloOkuyucu.Oku(dosya, dosyaAdi, TabloOkuyucu.BuyukDosyaAzamiSatir);
        if (tablo.Count < 2)
        {
            throw new DomainException("Dosyada başlık satırından sonra en az bir satır olmalıdır.");
        }

        var sutun = SutunlariEsle(tablo[0], isyeriId is null);
        Dictionary<string, Workplace> isyerleri;
        if (isyeriId is { } tek)
        {
            var w = await db.Workplaces.FirstOrDefaultAsync(x => x.Id == tek, ct).ConfigureAwait(false) ?? throw new NotFoundException("İşyeri bulunamadı.");
            isyerleri = new() { [w.SicilNo] = w };
        }
        else
        {
            isyerleri = await db.Workplaces.ToDictionaryAsync(w => w.SicilNo, ct).ConfigureAwait(false);
        }

        var satirlar = new List<Satir>(tablo.Count);
        var hatalar = new List<AphbHata>();
        var hataliSatir = 0;
        for (var i = 1; i < tablo.Count; i++)
        {
            var h = tablo[i];
            string? Al(Alan a) => sutun.TryGetValue(a, out var k) && k < h.Length && !string.IsNullOrWhiteSpace(h[k]) ? h[k].Trim() : null;
            var m = new List<string>();

            Workplace? isyeri = null;
            if (isyeriId is not null)
            {
                isyeri = isyerleri.Values.Single();
                if (Al(Alan.Sicil) is { } s && SicilNo.TryParse(s, out var sc, out _) && sc!.Deger != isyeri.SicilNo)
                {
                    m.Add("Satırdaki sicil numarası seçilen işyerine ait değil.");
                }
            }
            else if (!SicilNo.TryParse(Al(Alan.Sicil), out var sicil, out var sicilHata))
            {
                m.Add(sicilHata);
            }
            else if (!isyerleri.TryGetValue(sicil!.Deger, out isyeri))
            {
                m.Add("Sicil numarası kayıtlı bir işyerine ait değil (veya bu işyerini görme yetkiniz yok).");
            }

            var donem = DonemOku(Al(Alan.Donem), Al(Alan.Yil), Al(Alan.Ay));
            if (donem is null)
            {
                m.Add("Dönem okunamadı (örnek: 2026/05).");
            }

            var tc = new string([.. (Al(Alan.Tc) ?? string.Empty).Where(char.IsAsciiDigit)]);
            if (!TcGecerli(tc))
            {
                m.Add("TC kimlik numarası geçersiz.");
            }

            var gun = Tamsayi(Al(Alan.Gun));
            if (gun is null or < 0 or > 31)
            {
                m.Add("Prim günü 0–31 arasında bir sayı olmalıdır.");
            }

            var pek = Ondalik(Al(Alan.Pek)) ?? (Ondalik(Al(Alan.Ucret)) is { } u ? u + (Ondalik(Al(Alan.Ikramiye)) ?? 0m) : null);
            if (pek is null or < 0)
            {
                m.Add("Prime esas kazanç (PEK veya Ücret) okunamadı.");
            }

            var belge = new string([.. (Al(Alan.BelgeTuru) ?? "1").Where(char.IsAsciiDigit)]).TrimStart('0');
            var kanun = TesvikHesaplayici.KanunKodu(Al(Alan.Kanun)) ?? "00000";
            var adSoyad = Al(Alan.AdSoyad) ?? string.Join(' ', new[] { Al(Alan.Ad), Al(Alan.Soyad) }.Where(x => x is not null));
            var bilgi = new PersonelBilgileri(
                TarihOku(Al(Alan.Dogum), "Doğum tarihi", m),
                CinsiyetOku(Al(Alan.Cinsiyet), m),
                EvetHayir(Al(Alan.Engelli), "Engelli", m),
                EvetHayir(Al(Alan.Issiz), "Önceki 6 ay işsiz", m),
                EvetHayir(Al(Alan.Iskur), "İŞKUR kayıtlı", m),
                BelgeOku(Al(Alan.Belge), m),
                EvetHayir(Al(Alan.SosyalYardim), "Sosyal yardım hanesi", m),
                EvetHayir(Al(Alan.K2828), "2828 kapsamı", m),
                EvetHayir(Al(Alan.Arge), "Ar-Ge personeli", m));
            var giris = TarihOku(Al(Alan.IseGiris), "İşe giriş", m);
            var cikis = TarihOku(Al(Alan.IstenCikis), "İşten çıkış", m);

            if (m.Count > 0)
            {
                hataliSatir++;
                if (hatalar.Count < AzamiHata)
                {
                    hatalar.AddRange(m.Select(x => new AphbHata(i + 1, x)));
                }

                continue;
            }

            satirlar.Add(new Satir(i + 1, isyeri!.Id, donem!.Value.Sayi, tc, string.IsNullOrWhiteSpace(adSoyad) ? null : adSoyad, belge.Length == 0 ? "1" : belge,
                kanun, gun!.Value, pek!.Value, giris, cikis, Al(Alan.EksikGun), bilgi));
        }

        // Aynı personel / dönem / belge / kanun dosyada iki kez geçmemeli.
        foreach (var tekrar in satirlar.GroupBy(s => (s.IsyeriId, s.Tc, s.Donem, s.BelgeTuru, s.Kanun)).Where(g => g.Count() > 1))
        {
            hataliSatir += tekrar.Count() - 1;
            if (hatalar.Count < AzamiHata)
            {
                hatalar.Add(new AphbHata(tekrar.Skip(1).First().No, "Aynı personel, dönem, belge türü ve kanun numarası dosyada birden fazla kez geçiyor."));
            }
        }

        var isyeriIdleri = satirlar.Select(s => s.IsyeriId).Distinct().ToList();
        foreach (var id in isyeriIdleri)
        {
            await yetki.GerekliAsync(id, IsyeriIzni.Yazma, ct).ConfigureAwait(false);
        }

        var donemler = satirlar.Select(s => s.Donem).Distinct().Order().Select(d => Donem.Sayidan(d).ToString()).ToList();
        var personelSayisi = satirlar.Select(s => (s.IsyeriId, s.Tc)).Distinct().Count();
        if (!kaydet || hataliSatir > 0 || satirlar.Count == 0)
        {
            return new AphbIceAktarmaSonucu(false, tablo.Count - 1, hataliSatir, isyeriIdleri.Count, personelSayisi, 0, 0, 0, donemler, hatalar);
        }

        var (yeniPersonel, yeniHizmet, guncellenen) = await KaydetAsync(tenantId, satirlar, isyeriIdleri, ct).ConfigureAwait(false);
        denetim.Ekle(new DenetimOlayi("tesvik.aphb_ice_aktar", "hizmet_kaydi")
        {
            IsyeriId = isyeriIdleri.Count == 1 ? isyeriIdleri[0] : null,
            Ayrinti = new { Satir = satirlar.Count, Isyeri = isyeriIdleri.Count, Personel = personelSayisi, YeniPersonel = yeniPersonel, YeniHizmet = yeniHizmet, Guncellenen = guncellenen, Donemler = donemler },
        });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return new AphbIceAktarmaSonucu(true, tablo.Count - 1, 0, isyeriIdleri.Count, personelSayisi, yeniPersonel, yeniHizmet, guncellenen, donemler, []);
    }

    private async Task<(int YeniPersonel, int YeniHizmet, int Guncellenen)> KaydetAsync(Guid tenantId, List<Satir> satirlar, List<Guid> isyeriIdleri, CancellationToken ct)
    {
        var zaman = saat.GetUtcNow();
        var indeksler = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var tc in satirlar.Select(s => s.Tc).Distinct())
        {
            indeksler[tc] = await koruyucu.IndeksAsync(tenantId, TcBaglami, tc, ct).ConfigureAwait(false);
        }

        var personeller = (await db.Personeller.Where(p => isyeriIdleri.Contains(p.IsyeriId)).ToListAsync(ct).ConfigureAwait(false))
            .ToDictionary(p => (p.IsyeriId, p.TcIndeks));
        var yeniPersonel = 0;
        foreach (var grup in satirlar.GroupBy(s => (s.IsyeriId, s.Tc)))
        {
            var anahtar = (grup.Key.IsyeriId, indeksler[grup.Key.Tc]);
            var son = grup.OrderByDescending(s => s.Donem).First();
            var adSifreli = son.AdSoyad is { } ad ? await koruyucu.SifreleAsync(tenantId, $"{AdBaglami}:{grup.Key.IsyeriId:N}", ad, ct).ConfigureAwait(false) : null;
            if (!personeller.TryGetValue(anahtar, out var p))
            {
                var tcSifreli = await koruyucu.SifreleAsync(tenantId, $"{TcBaglami}:{grup.Key.IsyeriId:N}", grup.Key.Tc, ct).ConfigureAwait(false);
                p = new Personel(tenantId, grup.Key.IsyeriId, anahtar.Item2, tcSifreli, grup.Key.Tc[^2..], adSifreli, zaman);
                db.Personeller.Add(p);
                personeller[anahtar] = p;
                yeniPersonel++;
            }
            else
            {
                p.AdGuncelle(adSifreli);
                p.Guncellendi(zaman);
            }

            p.IseGiris = grup.Select(s => s.IseGiris).LastOrDefault(x => x is not null) ?? p.IseGiris;
            p.IstenCikis = son.IstenCikis ?? (grup.Any(s => s.IseGiris > p.IstenCikis) ? null : p.IstenCikis);
            foreach (var s in grup.OrderBy(s => s.Donem))
            {
                var b = s.Bilgi;
                p.DogumTarihi = b.Dogum ?? p.DogumTarihi;
                p.Cinsiyet = b.Cinsiyet ?? p.Cinsiyet;
                p.Engelli = b.Engelli ?? p.Engelli;
                p.OncekiAltiAyIssiz = b.Issiz ?? p.OncekiAltiAyIssiz;
                p.IskurKayitli = b.Iskur ?? p.IskurKayitli;
                p.MeslekiBelge = b.Belge ?? p.MeslekiBelge;
                p.SosyalYardimHanesi = b.SosyalYardim ?? p.SosyalYardimHanesi;
                p.Kapsam2828 = b.K2828 ?? p.Kapsam2828;
                p.ArgePersoneli = b.Arge ?? p.ArgePersoneli;
            }
        }

        var personelIdleri = personeller.Values.Select(p => p.Id).ToList();
        var donemSet = satirlar.Select(s => s.Donem).Distinct().ToList();
        var mevcut = (await db.HizmetKayitlari
                .Where(h => isyeriIdleri.Contains(h.IsyeriId) && donemSet.Contains(h.Donem))
                .ToListAsync(ct).ConfigureAwait(false))
            .ToDictionary(h => (h.PersonelId, h.Donem, h.BelgeTuru, h.Kanun));
        int yeni = 0, guncel = 0;
        foreach (var s in satirlar)
        {
            var p = personeller[(s.IsyeriId, indeksler[s.Tc])];
            if (mevcut.TryGetValue((p.Id, s.Donem, s.BelgeTuru, s.Kanun), out var h))
            {
                h.Guncelle(s.Gun, s.Pek, "APHB_DOSYA", zaman);
                h.EksikGunNedeni = s.EksikGun;
                guncel++;
            }
            else
            {
                db.HizmetKayitlari.Add(new HizmetKaydi(tenantId, s.IsyeriId, p.Id, s.Donem, s.BelgeTuru, s.Kanun, s.Gun, s.Pek, "APHB_DOSYA", zaman) { EksikGunNedeni = s.EksikGun });
                yeni++;
            }
        }

        return (yeniPersonel, yeni, guncel);
    }

    /// <summary>TC kimlik numarası algoritma kontrolü (11 hane, ilk hane 0 olamaz, 10. ve 11. hane kontrol haneleri).</summary>
    public static bool TcGecerli(string tc)
    {
        if (tc.Length != 11 || tc[0] == '0' || !tc.All(char.IsAsciiDigit))
        {
            return false;
        }

        var d = tc.Select(c => c - '0').ToArray();
        var tek = d[0] + d[2] + d[4] + d[6] + d[8];
        var cift = d[1] + d[3] + d[5] + d[7];
        var on = (((tek * 7) - cift) % 10 + 10) % 10;
        return d[9] == on && d[10] == d.Take(10).Sum() % 10;
    }

    private static Dictionary<Alan, int> SutunlariEsle(string[] baslik, bool sicilZorunlu)
    {
        var sonuc = new Dictionary<Alan, int>();
        for (var i = 0; i < baslik.Length; i++)
        {
            var n = Normalize(baslik[i]);
            foreach (var (alan, adlar) in Esleme)
            {
                if (adlar.Any(a => Normalize(a) == n))
                {
                    sonuc.TryAdd(alan, i);
                }
            }
        }

        var eksik = new List<string>();
        if (sicilZorunlu && !sonuc.ContainsKey(Alan.Sicil))
        {
            eksik.Add("İşyeri Sicil No (veya işyeri seçin)");
        }

        if (!sonuc.ContainsKey(Alan.Donem) && !(sonuc.ContainsKey(Alan.Yil) && sonuc.ContainsKey(Alan.Ay)))
        {
            eksik.Add("Dönem");
        }

        if (!sonuc.ContainsKey(Alan.Tc))
        {
            eksik.Add("TC Kimlik No");
        }

        if (!sonuc.ContainsKey(Alan.Gun))
        {
            eksik.Add("Prim Günü");
        }

        if (!sonuc.ContainsKey(Alan.Pek) && !sonuc.ContainsKey(Alan.Ucret))
        {
            eksik.Add("PEK");
        }

        if (eksik.Count > 0)
        {
            throw new DomainException($"Başlık satırında zorunlu sütun yok: {string.Join(", ", eksik)}. Şablonu indirip kullanın.");
        }

        return sonuc;
    }

    private static Donem? DonemOku(string? donem, string? yil, string? ay)
    {
        if (Donem.TryParse(donem, out var d))
        {
            return d;
        }

        // Excel tarih hücresi (ör. 01.05.2026 veya seri numarası).
        if (donem is not null && TarihCoz(donem) is { } t)
        {
            return Donem.Tarihten(t);
        }

        return Tamsayi(yil) is { } y && Tamsayi(ay) is { } a && a is >= 1 and <= 12 && y is > 2000 and < 2100 ? new Donem(y, a) : null;
    }

    private static int? Tamsayi(string? s) =>
        s is null ? null
        : int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i
        : decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) && d == Math.Floor(d) ? (int)d
        : null;

    /// <summary>"12.345,67" (Türkçe), "12345.67" (Excel ham değeri) ve "12,345.67" biçimleri.</summary>
    public static decimal? Ondalik(string? s)
    {
        if (string.IsNullOrWhiteSpace(s))
        {
            return null;
        }

        var t = s.Replace("TL", string.Empty, StringComparison.OrdinalIgnoreCase).Replace("₺", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal);
        var virgul = t.LastIndexOf(',');
        var nokta = t.LastIndexOf('.');
        var kultur = virgul > nokta ? CultureInfo.GetCultureInfo("tr-TR") : CultureInfo.InvariantCulture;
        return decimal.TryParse(t, NumberStyles.Number, kultur, out var d) ? decimal.Round(d, 2) : null;
    }

    private static DateOnly? TarihOku(string? s, string alan, List<string> hatalar)
    {
        if (s is null)
        {
            return null;
        }

        var t = TarihCoz(s);
        if (t is null)
        {
            hatalar.Add($"{alan} tarihi okunamadı (gg.aa.yyyy).");
        }

        return t;
    }

    internal static DateOnly? TarihCoz(string s)
    {
        string[] bicimler = ["dd.MM.yyyy", "d.M.yyyy", "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "dd-MM-yyyy"];
        if (DateOnly.TryParseExact(s.Split(' ')[0], bicimler, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
        {
            return d;
        }

        // Excel tarih seri numarası.
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var seri) && seri is > 20000 and < 80000
            ? DateOnly.FromDateTime(DateTime.FromOADate(seri))
            : null;
    }

    private static bool? EvetHayir(string? s, string alan, List<string> hatalar)
    {
        if (s is null)
        {
            return null;
        }

        var n = Normalize(s);
        if (n is "evet" or "e" or "1" or "var" or "true" or "x")
        {
            return true;
        }

        if (n is "hayir" or "h" or "0" or "yok" or "false")
        {
            return false;
        }

        hatalar.Add($"{alan} sütunu Evet/Hayır olmalıdır.");
        return null;
    }

    private static string? CinsiyetOku(string? s, List<string> hatalar)
    {
        if (s is null)
        {
            return null;
        }

        var n = Normalize(s);
        if (n is "k" or "kadin")
        {
            return "K";
        }

        if (n is "e" or "erkek")
        {
            return "E";
        }

        hatalar.Add("Cinsiyet K/E olmalıdır.");
        return null;
    }

    private static string? BelgeOku(string? s, List<string> hatalar)
    {
        if (s is null)
        {
            return null;
        }

        var n = Normalize(s);
        if (n is "yok" or "hayir")
        {
            return "Yok";
        }

        if (n is "myb" or "meslekiyeterlilik" or "meslekiyeterlilikbelgesi")
        {
            return "Myb";
        }

        if (n is "meslekiegitim" or "meslekiteknikegitim" or "iskurkursu" or "kurs")
        {
            return "MeslekiEgitim";
        }

        hatalar.Add("Mesleki belge Yok, MYB veya Mesleki Eğitim olmalıdır.");
        return null;
    }

    internal static string Normalize(string s)
    {
        var sb = new StringBuilder();
        foreach (var ch in s.Trim().ToLower(CultureInfo.GetCultureInfo("tr-TR")))
        {
            var k = ch switch { 'ş' => 's', 'ı' => 'i', 'ğ' => 'g', 'ü' => 'u', 'ö' => 'o', 'ç' => 'c', _ => ch };
            if (char.IsAsciiLetterOrDigit(k))
            {
                sb.Append(k);
            }
        }

        return sb.ToString();
    }
}
