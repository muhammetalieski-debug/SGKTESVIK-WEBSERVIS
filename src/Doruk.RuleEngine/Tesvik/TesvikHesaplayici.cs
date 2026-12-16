using System.Globalization;

namespace Doruk.RuleEngine.Tesvik;

public enum SonucDurumu
{
    Uygun,

    /// <summary>Eksik veri veya doğrulanmamış kural: uygun kabul edilmez, kullanıcı kontrolü bekler.</summary>
    KontrolBekliyor,

    UygunDegil,

    /// <summary>
    /// Kişiye özel statü (engelli, 2828, sosyal yardım, Ar-Ge personeli) girilmemiş: teşvik bu kişi için
    /// değerlendirilmedi. Öneriyi etkilemez; bilgi girilince yeniden hesaplanır.
    /// </summary>
    Degerlendirilmedi,
}

/// <summary>Bir personel için bir teşvikin hesap sonucu.</summary>
public sealed record TesvikSecenegi(
    string Kod,
    string Ad,
    SonucDurumu Durum,
    decimal Tutar,
    int? KalanSureAy,
    IReadOnlyList<string> Gerekceler,
    string Formul,
    bool IlaveIstihdamGerekli);

/// <summary>
/// Teşvik tutarı ve uygunluk hesabı. Saf hesaplama: veritabanına veya SGK'ya erişmez, aynı girdiyle aynı sonucu verir.
/// Oranlar, sınırlar, süreler ve tarihler <see cref="ParametreTablosu"/> ile <see cref="TesvikTanimi"/>'ndan okunur.
/// <para>
/// Varsayımlar (sonuçta açıkça yazılır): belgelerin yasal süresinde verildiği ve primlerin süresinde ödendiği SGK'dan
/// sorgulanamadığı için kontrol edilmez; teşvik tutarı aylık prim tahakkukundaki indirimdir.
/// </para>
/// </summary>
public sealed class TesvikHesaplayici(ParametreTablosu parametreler, IReadOnlyList<TesvikTanimi> katalog)
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public IReadOnlyList<TesvikTanimi> Katalog { get; } = katalog;

    public ParametreTablosu Parametreler { get; } = parametreler;

    /// <summary>Personel bazındaki yürürlükteki her teşvik için ayrı sonuç.</summary>
    public IReadOnlyList<TesvikSecenegi> Secenekler(PersonelBilgisi p, HizmetBilgisi h, IsyeriBilgisi i)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(h);
        ArgumentNullException.ThrowIfNull(i);
        return [.. Katalog
            .Where(t => !t.IsyeriBazinda && t.Yontem != HesapYontemi.Hesaplanmaz && t.Yururlukte(h.Donem))
            .Select(t => Hesapla(t, p, h, i))];
    }

    /// <summary>
    /// Personelin bildirildiği mevcut kanunun tutarı (şartlar kontrol edilmez: SGK belgeyi kabul etmiştir).
    /// Katalogda formülü olmayan kanunlar için <c>null</c>.
    /// </summary>
    public decimal? MevcutTutar(HizmetBilgisi h, IsyeriBilgisi i)
    {
        ArgumentNullException.ThrowIfNull(h);
        var kod = KanunKodu(h.MevcutKanun);
        if (kod is null)
        {
            return 0m;
        }

        var t = Katalog.FirstOrDefault(x => x.Kod == kod && !x.IsyeriBazinda && x.Yontem != HesapYontemi.Hesaplanmaz);
        if (t is null)
        {
            return null;
        }

        try
        {
            return Tutar(t.Yontem, h, i, new List<string>()).Tutar;
        }
        catch (ParametreEksikException)
        {
            return null;
        }
    }

    /// <summary>APHB'deki kanun numarasını 5 haneli koda çevirir; "00000" ve boş değer teşviksiz sayılır.</summary>
    public static string? KanunKodu(string? kanun)
    {
        if (string.IsNullOrWhiteSpace(kanun))
        {
            return null;
        }

        var rakam = new string([.. kanun.Where(char.IsDigit)]);
        if (rakam.Length is 0 or > 5 || rakam.All(c => c == '0'))
        {
            return null;
        }

        return rakam.PadLeft(5, '0');
    }

    public TesvikSecenegi Hesapla(TesvikTanimi t, PersonelBilgisi p, HizmetBilgisi h, IsyeriBilgisi i)
    {
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(h);
        ArgumentNullException.ThrowIfNull(i);
        var k = new Kontrol();
        if (t.Dogrulama == DogrulamaDurumu.Dogrulanmadi)
        {
            k.Eksik("Bu teşvikin kuralları resmî kaynaktan tam doğrulanmadı");
        }

        if (h.PrimGunu <= 0)
        {
            k.Engel("Dönemde prim günü yok");
        }

        if (t.IseGirisBaslangic is not null || t.IseGirisBitis is not null)
        {
            if (p.IseGiris is not { } giris)
            {
                k.Eksik("İşe giriş tarihi bilinmiyor");
            }
            else if (giris < t.IseGirisBaslangic || giris > t.IseGirisBitis)
            {
                k.Engel($"İşe giriş tarihi teşvik aralığında değil ({Tarih(t.IseGirisBaslangic)} – {Tarih(t.IseGirisBitis)})");
            }
        }

        int? kalan = null;
        try
        {
            kalan = t.Kod switch
            {
                "05510" => Sart05510(h, i, k),
                "06111" => Sart06111(p, h, i, k),
                "14857" => Sart14857(p, i, k),
                "05746" => Sart05746(t, p, h, i, k),
                "02828" => Sart02828(p, h, k),
                "03294" => Sart03294(p, k),
                _ => KatalogDisi(k),
            };
        }
        catch (ParametreEksikException e)
        {
            k.Eksik(e.Message);
        }

        decimal tutar = 0;
        var formul = string.Empty;
        try
        {
            (tutar, formul) = Tutar(t.Yontem, h, i, k.Notlar);
        }
        catch (ParametreEksikException e)
        {
            k.Eksik(e.Message);
        }

        k.Not("Belgelerin yasal süresinde verildiği ve primlerin ödendiği varsayıldı (SGK'dan sorgulanmadı)");
        return new TesvikSecenegi(t.Kod, t.Ad, k.Durum, tutar, kalan, k.Gerekceler, formul, t.IlaveIstihdamGerekli);
    }

    private static int? KatalogDisi(Kontrol k)
    {
        k.Eksik("Bu teşvik için uygunluk kuralları tanımlı değil");
        return null;
    }

    private static int? Sart05510(HizmetBilgisi h, IsyeriBilgisi i, Kontrol k)
    {
        OzelSektorSartlari(i, k, borcAsgariUcretKabul: false);
        if (h.BelgeTuru is { } b && b.TrimStart('0') == "2")
        {
            k.Engel("Sosyal güvenlik destek primine tabi çalışan (belge türü 2) yararlanamaz");
        }

        if (i.ImalatSektoru is null)
        {
            k.Eksik("İşyerinin imalat sektöründe olup olmadığı girilmemiş (indirim puanı buna bağlı)");
        }

        return null;
    }

    private int? Sart06111(PersonelBilgisi p, HizmetBilgisi h, IsyeriBilgisi i, Kontrol k)
    {
        OzelSektorSartlari(i, k, borcAsgariUcretKabul: false);
        if (p.OncekiAltiAyIssiz is null)
        {
            k.Eksik("İşe girişten önceki 6 ayda işsiz olup olmadığı bilinmiyor");
        }
        else if (p.OncekiAltiAyIssiz == false)
        {
            k.Engel("İşe girişten önceki 6 ayda işsiz değil");
        }

        if (p.DogumTarihi is not { } dogum || p.IseGiris is not { } giris)
        {
            k.Eksik("Doğum tarihi veya işe giriş tarihi bilinmiyor");
            return null;
        }

        var yas = Yas(dogum, giris);
        if (yas < 18)
        {
            k.Engel("İşe giriş tarihinde 18 yaşından küçük");
            return null;
        }

        if (p.Cinsiyet is null || p.Belge is null || p.IskurKayitli is null)
        {
            // Kadın veya 29 yaş altı kesinse kişi her durumda yararlanır; bilinmeyen yalnızca sürenin uzunluğudur.
            // En kısa süre dolmadıysa sonuç kesin, kalan süre "en az" olarak verilir.
            if (p.Cinsiyet == Cinsiyet.Kadin || yas < 29)
            {
                var enKisa = SureSiniri(true, h.Donem, enUzun: false);
                var asgariKalan = Kalan(enKisa, "06111", p, h.Donem);
                if (asgariKalan > 0)
                {
                    k.Not($"Kalan süre en az {asgariKalan} ay; mesleki belge ve İŞKUR kaydı girilirse uzayabilir");
                    return OrtalamaSarti06111(i, giris, k, asgariKalan);
                }
            }

            // Bilinmeyen bilgilerle mümkün olan en uzun süre bile dolduysa kişi aday değildir.
            var gecen = h.Donem.AyFarki(Donem.Tarihten(giris));
            var enUzun = p.Cinsiyet == Cinsiyet.Erkek && yas >= 29 ? EnUzun(false, h.Donem) : EnUzun(true, h.Donem);
            if (gecen >= enUzun)
            {
                k.Engel($"İşe girişten bu yana {gecen} ay geçti; en uzun yararlanma süresi ({enUzun} ay) dolmuş");
            }
            else
            {
                k.Eksik("Yararlanma süresi için cinsiyet, mesleki belge ve İŞKUR kaydı bilgisi gerekli");
            }

            return null;
        }

        var gencVeyaKadin = p.Cinsiyet == Cinsiyet.Kadin || yas < 29;
        if (!gencVeyaKadin && p.Belge == MeslekiBelge.Yok && p.IskurKayitli == false)
        {
            k.Engel("29 yaş üstü erkek: mesleki belge veya İŞKUR kaydı yok");
            return null;
        }

        var sure = (int)Parametreler.Gerekli(ParametreAnahtari.Sure06111(gencVeyaKadin, p.Belge.Value, p.IskurKayitli.Value), h.Donem.Ilk).Deger;
        var kalan = Kalan(sure, "06111", p, h.Donem);
        if (kalan <= 0)
        {
            k.Engel($"Yararlanma süresi ({sure} ay) doldu");
        }

        return OrtalamaSarti06111(i, giris, k, kalan);
    }

    private static int OrtalamaSarti06111(IsyeriBilgisi i, DateOnly giris, Kontrol k, int kalan)
    {
        if (i.AltiAylikOrtalama(Donem.Tarihten(giris)) is null)
        {
            k.Eksik("İşe giriş ayından önceki 6 aylık sigortalı ortalaması hesaplanamadı (APHB verisi eksik)");
        }

        k.Not("İlave istihdam şartı işyeri kontenjanıyla birlikte değerlendirilir");
        return Math.Max(kalan, 0);
    }

    private static readonly bool[] IskurDurumlari = [false, true];

    private int EnUzun(bool gencVeyaKadin, Donem donem) => SureSiniri(gencVeyaKadin, donem, enUzun: true);

    private int SureSiniri(bool gencVeyaKadin, Donem donem, bool enUzun)
    {
        var sureler = Enum.GetValues<MeslekiBelge>()
            .SelectMany(b => IskurDurumlari.Select(i => Parametreler.Bul(ParametreAnahtari.Sure06111(gencVeyaKadin, b, i), donem.Ilk)))
            .Where(p => p is not null)
            .Select(p => (int)p!.Deger)
            .ToList();
        return sureler.Count == 0 ? 0 : enUzun ? sureler.Max() : sureler.Min();
    }

    private static int? Sart14857(PersonelBilgisi p, IsyeriBilgisi i, Kontrol k)
    {
        BilgiSarti(p.Engelli, "engelli sigortalı olduğu", k, statu: true);
        if (i.Kamu is null)
        {
            k.Eksik("İşyerinin özel sektör olup olmadığı girilmemiş");
        }
        else if (i.Kamu == true)
        {
            k.Engel("Kamu işyeri (özel sektör şartı)");
        }

        return null;
    }

    private static int? Sart05746(TesvikTanimi t, PersonelBilgisi p, HizmetBilgisi h, IsyeriBilgisi i, Kontrol k)
    {
        BilgiSarti(p.ArgePersoneli, "Ar-Ge/tasarım/destek personeli veya 4691 kapsamında GV istisnalı personel olduğu", k, statu: true);
        if (i.AltIsveren)
        {
            k.Engel("Alt işverenlere ait işyerleri yararlanamaz");
        }

        if (i.IhaleIsi == true)
        {
            k.Engel("2886/4734 kapsamındaki alım ve yapım işi");
        }
        else if (i.IhaleIsi is null)
        {
            k.Eksik("İhale (2886/4734) işi olup olmadığı girilmemiş");
        }

        BorcSarti(i, k, borcAsgariUcretKabul: true);
        k.Not("Destek personeli Ar-Ge personelinin %10'unu aşamaz; özel bina inşaatı işyerleri yararlanamaz");
        return t.UygulamaBitis is { } bitis ? Math.Max(Donem.Tarihten(bitis).AyFarki(h.Donem) + 1, 0) : null;
    }

    private int? Sart02828(PersonelBilgisi p, HizmetBilgisi h, Kontrol k)
    {
        BilgiSarti(p.Kapsam2828, "2828 Ek 1 kapsamında (sosyal hizmetlerden yararlanan) olduğu", k, statu: true);
        var sure = (int)Parametreler.Gerekli(ParametreAnahtari.Sure02828Ay, h.Donem.Ilk).Deger;
        if (p.IseGiris is null)
        {
            return null;
        }

        var kalan = Kalan(sure, "02828", p, h.Donem);
        if (kalan <= 0)
        {
            k.Engel($"Yararlanma süresi ({sure} ay) doldu");
        }

        return Math.Max(kalan, 0);
    }

    private static int? Sart03294(PersonelBilgisi p, Kontrol k)
    {
        BilgiSarti(p.SosyalYardimHanesi, "işe girişten önceki 1 yılda nakdi düzenli sosyal yardım alan hanede bulunduğu", k, statu: true);
        BilgiSarti(p.IskurKayitli, "İŞKUR'a kayıtlı işsiz olduğu", k);
        return null;
    }

    private static void BilgiSarti(bool? deger, string aciklama, Kontrol k, bool statu = false)
    {
        if (deger is null && statu)
        {
            k.Statu($"Personelin {aciklama} girilmemiş");
        }
        else if (deger is null)
        {
            k.Eksik($"Personelin {aciklama} bilinmiyor");
        }
        else if (deger == false)
        {
            k.Engel($"Personelin {aciklama} şartı sağlanmıyor");
        }
    }

    private static void OzelSektorSartlari(IsyeriBilgisi i, Kontrol k, bool borcAsgariUcretKabul)
    {
        if (i.Kamu is null)
        {
            k.Eksik("İşyerinin özel sektör olup olmadığı girilmemiş");
        }
        else if (i.Kamu == true)
        {
            k.Engel("5335 m.30/2 kapsamında kamu işyeri");
        }

        if (i.IhaleIsi is null)
        {
            k.Eksik("İhale (2886/4734) işi olup olmadığı girilmemiş");
        }
        else if (i.IhaleIsi == true)
        {
            k.Engel("2886/4734 kapsamındaki alım ve yapım işi");
        }

        if (i.KayitDisiTespit is null)
        {
            k.Eksik("Kayıt dışı / sahte sigortalı tespiti bilgisi girilmemiş");
        }
        else if (i.KayitDisiTespit == true)
        {
            k.Engel("Kayıt dışı veya sahte sigortalı tespiti var");
        }

        BorcSarti(i, k, borcAsgariUcretKabul);
    }

    private static void BorcSarti(IsyeriBilgisi i, Kontrol k, bool borcAsgariUcretKabul)
    {
        switch (i.Borc)
        {
            case BorcDurumu.Bilinmiyor:
                k.Eksik("SGK borç durumu bilinmiyor");
                break;
            case BorcDurumu.Var:
                k.Engel("Vadesi geçmiş SGK borcu var (yapılandırılmamış)");
                break;
            case BorcDurumu.AsgariUcretAltinda when !borcAsgariUcretKabul:
                k.Engel("Vadesi geçmiş SGK borcu var (bu teşvikte tutar sınırı yok)");
                break;
            default:
                break;
        }
    }

    private static int Kalan(int sureAy, string kod, PersonelBilgisi p, Donem donem)
    {
        var kullanilan = p.KullanilanAy.TryGetValue(kod, out var ay)
            ? ay
            : p.IseGiris is { } g ? donem.AyFarki(Donem.Tarihten(g)) : 0;
        return sureAy - kullanilan;
    }

    private (decimal Tutar, string Formul) Tutar(HesapYontemi yontem, HizmetBilgisi h, IsyeriBilgisi i, List<string> notlar)
    {
        var tarih = h.Donem.Ilk;
        var myo = Oran(ParametreAnahtari.IsverenMyo, tarih, notlar);
        var gss = Oran(ParametreAnahtari.IsverenGss, tarih, notlar);
        var kv = i.KisaVadeOrani ?? Oran(ParametreAnahtari.IsverenKisaVadeVarsayilan, tarih, notlar);
        var isveren = myo + gss + kv;
        var pek = h.Pek;
        var alt = Yuvarla(Oran(ParametreAnahtari.AsgariUcretBrutAylik, tarih, notlar) / 30m) * h.PrimGunu;
        var altPek = Math.Min(pek, alt);
        decimal Puan() => Oran(i.ImalatSektoru == true ? ParametreAnahtari.Indirim5510Imalat : ParametreAnahtari.Indirim5510ImalatDisi, tarih, notlar);

        switch (yontem)
        {
            case HesapYontemi.PuanIndirimi:
                {
                    var puan = Puan();
                    return (Yuvarla(puan * pek), $"%{Yuzde(puan)} × PEK {Para(pek)}");
                }

            case HesapYontemi.IsverenPayiTamami:
                return (Yuvarla(isveren * pek), $"%{Yuzde(isveren)} (işveren MYÖ+GSS+KV) × PEK {Para(pek)}");

            case HesapYontemi.IsverenPayiAltSinirPuanGercek:
                {
                    var puan = Puan();
                    return (Yuvarla((puan * pek) + ((isveren - puan) * altPek)),
                        $"%{Yuzde(puan)} × PEK {Para(pek)} + %{Yuzde(isveren - puan)} × alt sınır {Para(altPek)}");
                }

            case HesapYontemi.IsverenPayiYarisi:
                {
                    var puan = Puan();
                    return (Yuvarla((puan * pek) + ((isveren - puan) / 2m * pek)),
                        $"%{Yuzde(puan)} × PEK + %{Yuzde((isveren - puan) / 2m)} (kalan işveren payının yarısı) × PEK {Para(pek)}");
                }

            case HesapYontemi.TumPrimlerAltSinir:
                {
                    var tum = isveren + Oran(ParametreAnahtari.IsverenIssizlik, tarih, notlar)
                        + Oran(ParametreAnahtari.SigortaliMyo, tarih, notlar)
                        + Oran(ParametreAnahtari.SigortaliGss, tarih, notlar)
                        + Oran(ParametreAnahtari.SigortaliIssizlik, tarih, notlar);
                    return (Yuvarla(tum * altPek), $"%{Yuzde(tum)} (sigortalı+işveren+işsizlik) × alt sınır {Para(altPek)}");
                }

            case HesapYontemi.IsverenPayiAltSinir:
                return (Yuvarla(isveren * altPek), $"%{Yuzde(isveren)} × alt sınır {Para(altPek)}");

            default:
                return (0m, "İşyeri bazında hesaplanır");
        }
    }

    private decimal Oran(string anahtar, DateOnly tarih, List<string> notlar)
    {
        var p = Parametreler.Gerekli(anahtar, tarih);
        if (p.Dogrulama == DogrulamaDurumu.Dogrulanmadi)
        {
            notlar.Add($"DOĞRULANMADI: {anahtar} parametresi");
        }

        return p.Deger;
    }

    public static int Yas(DateOnly dogum, DateOnly tarih)
    {
        var yas = tarih.Year - dogum.Year;
        return dogum.AddYears(yas) > tarih ? yas - 1 : yas;
    }

    public static decimal Yuvarla(decimal d) => Math.Round(d, 2, MidpointRounding.AwayFromZero);

    private static string Yuzde(decimal oran) => (oran * 100m).ToString("0.###", Tr);

    private static string Para(decimal d) => d.ToString("N2", Tr);

    private static string Tarih(DateOnly? t) => t?.ToString("dd.MM.yyyy", Tr) ?? "…";

    /// <summary>Şart kontrollerini toplar: engel varsa uygun değil, yalnızca eksik varsa kontrol bekliyor.</summary>
    internal sealed class Kontrol
    {
        private readonly List<string> _engeller = [];
        private readonly List<string> _eksikler = [];
        private readonly List<string> _statuler = [];

        public List<string> Notlar { get; } = [];

        public void Engel(string m) => _engeller.Add(m);

        public void Eksik(string m) => _eksikler.Add(m);

        public void Statu(string m) => _statuler.Add(m);

        public void Not(string m) => Notlar.Add(m);

        public SonucDurumu Durum
        {
            get
            {
                var dogrulanmadi = Notlar.Any(n => n.StartsWith("DOĞRULANMADI", StringComparison.Ordinal));
                return _engeller.Count > 0 ? SonucDurumu.UygunDegil
                    : _statuler.Count > 0 ? SonucDurumu.Degerlendirilmedi
                    : _eksikler.Count > 0 || dogrulanmadi ? SonucDurumu.KontrolBekliyor
                    : SonucDurumu.Uygun;
            }
        }

        public IReadOnlyList<string> Gerekceler =>
            [.. _engeller.Select(e => "Uygun değil: " + e), .. _statuler.Select(e => "Değerlendirilmedi: " + e), .. _eksikler.Select(e => "Kontrol bekliyor: " + e), .. Notlar];
    }
}
