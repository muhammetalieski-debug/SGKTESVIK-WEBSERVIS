using System.Globalization;

namespace Doruk.RuleEngine.Tesvik;

/// <summary>Bir mevzuat bilgisinin resmî kaynaktan doğrulanma durumu.</summary>
public enum DogrulamaDurumu
{
    /// <summary>Resmî kaynaktan (destekal.sgk.gov.tr, mevzuat.gov.tr, Resmî Gazete, SGK genelgesi) okundu.</summary>
    Dogrulandi,

    /// <summary>Kaynak okunamadı veya ayrıntı eksik. Bu bilgiye dayanan sonuç "kontrol bekliyor" sayılır.</summary>
    Dogrulanmadi,

    /// <summary>Yürürlükten kalktı; hesaplanmaz, aktif gösterilmez.</summary>
    Kaldirildi,
}

/// <summary>Teşvikin tutarını hangi formülün hesapladığı. Oranlar ve tarihler formülde değil, parametre tablosundadır.</summary>
public enum HesapYontemi
{
    /// <summary>5510 m.81/1-ı: MYÖ işveren hissesinden puan indirimi × PEK.</summary>
    PuanIndirimi,

    /// <summary>4447 Geç.10 (06111): işveren hissesinin tamamı × PEK.</summary>
    IsverenPayiTamami,

    /// <summary>4857 m.30 (14857): puan indirimi gerçek PEK'ten, kalan işveren hissesi SPEK alt sınırından.</summary>
    IsverenPayiAltSinirPuanGercek,

    /// <summary>5746 m.3 (05746/15746): puan indirimi + kalan işveren hissesinin yarısı × PEK.</summary>
    IsverenPayiYarisi,

    /// <summary>2828 Ek 1 (02828): sigortalı + işveren hisseleri ve işsizlik primi tamamı × SPEK alt sınırı.</summary>
    TumPrimlerAltSinir,

    /// <summary>3294 Ek 2 (03294): işveren hissesinin tamamı × SPEK alt sınırı.</summary>
    IsverenPayiAltSinir,

    /// <summary>5510 Geç.112 asgari ücret desteği: prim günü × günlük tutar (işyeri bazında).</summary>
    GunlukSabitTutar,

    /// <summary>4447 Ek 4: işsizlik sigortası işveren hissesinde puan indirimi × PEK (işyeri bazında).</summary>
    IssizlikIndirimi,

    /// <summary>Formülü doğrulanmadığı için hesaplanmaz; katalogda bilgi olarak durur.</summary>
    Hesaplanmaz,
}

/// <summary>Tarih aralığıyla geçerli tek bir mevzuat parametresi (oran, tutar, sınır).</summary>
public sealed record ParametreDegeri(
    string Anahtar,
    DateOnly Baslangic,
    DateOnly? Bitis,
    decimal Deger,
    DogrulamaDurumu Dogrulama,
    string? KaynakUrl);

/// <summary>
/// Teşvik kataloğundaki bir kayıt. Tarihler ve dayanaklar veritabanındaki <c>tesvik_tanimlari</c> tablosundan gelir.
/// </summary>
public sealed record TesvikTanimi(
    string Kod,
    string Ad,
    string YasalDayanak,
    string? KaynakUrl,
    HesapYontemi Yontem,
    DateOnly UygulamaBaslangic,
    DateOnly? UygulamaBitis,
    DateOnly? IseGirisBaslangic,
    DateOnly? IseGirisBitis,
    bool IlaveIstihdamGerekli,
    bool IsyeriBazinda,
    DogrulamaDurumu Dogrulama,
    IReadOnlyList<string> BirlikteUygulanabilir,
    string? Notlar)
{
    /// <summary>Dönemde yürürlükte mi (kaldırılmış olanlar hiçbir dönemde yürürlükte değildir).</summary>
    public bool Yururlukte(Donem donem) =>
        Dogrulama != DogrulamaDurumu.Kaldirildi
        && donem.Son >= UygulamaBaslangic
        && (UygulamaBitis is null || donem.Ilk <= UygulamaBitis);
}

/// <summary>Bordro dönemi (yıl/ay).</summary>
public readonly record struct Donem(int Yil, int Ay) : IComparable<Donem>
{
    public DateOnly Ilk => new(Yil, Ay, 1);

    public DateOnly Son => Ilk.AddMonths(1).AddDays(-1);

    /// <summary>yyyyMM biçiminde sayı (veritabanı anahtarı).</summary>
    public int Sayi => (Yil * 100) + Ay;

    public static Donem Sayidan(int yyyyMM) => new(yyyyMM / 100, yyyyMM % 100);

    public static Donem Tarihten(DateOnly t) => new(t.Year, t.Month);

    public Donem Ekle(int ay)
    {
        var toplam = (Yil * 12) + (Ay - 1) + ay;
        return new Donem(toplam / 12, (toplam % 12) + 1);
    }

    /// <summary><paramref name="onceki"/> ile bu dönem arasındaki ay farkı (aynı ay = 0).</summary>
    public int AyFarki(Donem onceki) => ((Yil - onceki.Yil) * 12) + (Ay - onceki.Ay);

    public int CompareTo(Donem other) => Sayi.CompareTo(other.Sayi);

    public static bool operator <(Donem a, Donem b) => a.Sayi < b.Sayi;

    public static bool operator >(Donem a, Donem b) => a.Sayi > b.Sayi;

    public static bool operator <=(Donem a, Donem b) => a.Sayi <= b.Sayi;

    public static bool operator >=(Donem a, Donem b) => a.Sayi >= b.Sayi;

    public override string ToString() => $"{Yil:0000}/{Ay:00}";

    public static bool TryParse(string? metin, out Donem donem)
    {
        donem = default;
        if (string.IsNullOrWhiteSpace(metin))
        {
            return false;
        }

        var rakam = new string([.. metin.Where(char.IsDigit)]);
        if (rakam.Length != 6 || !int.TryParse(rakam, NumberStyles.None, CultureInfo.InvariantCulture, out var s))
        {
            return false;
        }

        // "2026/05", "202605", "05/2026" biçimleri.
        var d = s / 100 > 1900 ? Sayidan(s) : new Donem(s % 10000, s / 10000);
        if (d.Ay is < 1 or > 12 || d.Yil is < 2000 or > 2100)
        {
            return false;
        }

        donem = d;
        return true;
    }
}

/// <summary>Parametre bulunamadı: tarih aralığında tanımlı değer yok. Hesap "kontrol bekliyor" olur.</summary>
public sealed class ParametreEksikException(string anahtar, DateOnly tarih)
    : Exception($"'{anahtar}' parametresi {tarih:dd.MM.yyyy} için tanımlı değil.")
{
    public string Anahtar { get; } = anahtar;
}

/// <summary>Tarih bazlı mevzuat parametre tablosu (salt okunur, bellek içi).</summary>
public sealed class ParametreTablosu
{
    private readonly Dictionary<string, List<ParametreDegeri>> _degerler;

    public ParametreTablosu(IEnumerable<ParametreDegeri> degerler)
    {
        ArgumentNullException.ThrowIfNull(degerler);
        _degerler = degerler
            .GroupBy(d => d.Anahtar, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(d => d.Baslangic).ToList(), StringComparer.Ordinal);
    }

    public ParametreDegeri? Bul(string anahtar, DateOnly tarih) =>
        _degerler.TryGetValue(anahtar, out var liste)
            ? liste.FirstOrDefault(d => d.Baslangic <= tarih && (d.Bitis is null || tarih <= d.Bitis))
            : null;

    public ParametreDegeri Gerekli(string anahtar, DateOnly tarih) =>
        Bul(anahtar, tarih) is { Dogrulama: not DogrulamaDurumu.Kaldirildi } d ? d : throw new ParametreEksikException(anahtar, tarih);
}

/// <summary>Parametre tablosundaki anahtarlar. Değerler kodda değil, tabloda tutulur.</summary>
public static class ParametreAnahtari
{
    public const string AsgariUcretBrutAylik = "ASGARI_UCRET_BRUT_AYLIK";
    public const string SpekUstKat = "SPEK_UST_KAT";
    public const string IsverenMyo = "ISVEREN_MYO_ORANI";
    public const string IsverenGss = "ISVEREN_GSS_ORANI";
    public const string IsverenKisaVadeVarsayilan = "ISVEREN_KISA_VADE_VARSAYILAN";
    public const string IsverenIssizlik = "ISVEREN_ISSIZLIK_ORANI";
    public const string SigortaliMyo = "SIGORTALI_MYO_ORANI";
    public const string SigortaliGss = "SIGORTALI_GSS_ORANI";
    public const string SigortaliIssizlik = "SIGORTALI_ISSIZLIK_ORANI";
    public const string Indirim5510Imalat = "INDIRIM_5510_IMALAT";
    public const string Indirim5510ImalatDisi = "INDIRIM_5510_IMALAT_DISI";
    public const string AsgariUcretDestegiGunluk = "ASGARI_UCRET_DESTEGI_GUNLUK";
    public const string AsgariUcretDestegiEsik = "ASGARI_UCRET_DESTEGI_ESIK_GUNLUK";
    public const string AsgariUcretDestegiEsikTis = "ASGARI_UCRET_DESTEGI_ESIK_GUNLUK_TIS";
    public const string AsgariUcretDestegiEsikMaden = "ASGARI_UCRET_DESTEGI_ESIK_GUNLUK_MADEN";
    public const string Ek4IssizlikIndirimi = "EK4_ISSIZLIK_INDIRIM_PUANI";
    public const string Ek4AsgariCalisan = "EK4_ASGARI_CALISAN";
    public const string Ek4SureYil = "EK4_SURE_YIL";

    /// <summary>İş kazasının SGK'ya bildirim süresi (kazadan sonraki iş günü sayısı), 5510 s.K. m.13.</summary>
    public const string IsKazasiBildirimIsGunu = "ISKAZASI_BILDIRIM_IS_GUNU";
    public const string Sure02828Ay = "SURE_02828_AY";
    public const string ArgeDestekPersoneliOrani = "ARGE_DESTEK_PERSONELI_AZAMI_ORAN";

    /// <summary>06111 yararlanma süresi (ay): <c>SURE_06111_{GRUP}_{BELGE}[_ISKUR]</c>. GRUP: GK (kadın veya 18-29 erkek), E29 (29 yaş üstü erkek).</summary>
    public static string Sure06111(bool gencVeyaKadin, MeslekiBelge belge, bool iskur) =>
        $"SURE_06111_{(gencVeyaKadin ? "GK" : "E29")}_{belge.ToString().ToUpperInvariant()}{(iskur ? "_ISKUR" : string.Empty)}";
}
