using Doruk.RuleEngine.Tesvik;

namespace Doruk.UnitTests.Tesvik;

/// <summary>
/// Hesap sonuçları destekal.sgk.gov.tr'deki 2026 örnek tablolarıyla karşılaştırılır (SPEK alt sınırı 33.030 TL,
/// üst sınırı 297.270 TL, 30 gün).
/// </summary>
public sealed class TesvikHesaplayiciTests
{
    private const double Alt = 33030;
    private const double Ust = 297270;
    private static readonly Donem Aralik2026 = new(2026, 12);

    private static readonly TesvikHesaplayici Hesap = new(new ParametreTablosu(MevzuatTohumu.Parametreler), MevzuatTohumu.Katalog);

    /// <summary>Bütün işyeri şartları bilinen ve sağlanan özel sektör işyeri.</summary>
    public static IsyeriBilgisi TamIsyeri(bool imalat = false) => new()
    {
        ImalatSektoru = imalat,
        Kamu = false,
        IhaleIsi = false,
        Borc = BorcDurumu.Yok,
        KayitDisiTespit = false,
        TopluIsSozlesmesi = false,
        LinyitTaskomuru = false,
        DonemSigortaliSayisi = 20,
        AltiAylikOrtalama = _ => 15m,
    };

    private static PersonelBilgisi Kisi(Action<PersonelBilgisi>? _ = null) => new()
    {
        PersonelId = Guid.NewGuid(),
        DogumTarihi = new DateOnly(2000, 5, 1),
        Cinsiyet = Cinsiyet.Kadin,
        IseGiris = new DateOnly(2026, 6, 1),
        Engelli = false,
        OncekiAltiAyIssiz = true,
        IskurKayitli = false,
        Belge = MeslekiBelge.Yok,
        SosyalYardimHanesi = false,
        Kapsam2828 = false,
        ArgePersoneli = false,
    };

    private static HizmetBilgisi Hizmet(decimal pek, string? kanun = null) => new(Aralik2026, 30, pek, "1", kanun);

    private static TesvikSecenegi Secenek(string kod, PersonelBilgisi p, double pek, IsyeriBilgisi? i = null) =>
        Hesap.Secenekler(p, Hizmet((decimal)pek), i ?? TamIsyeri()).Single(s => s.Kod == kod);

    [Theory]
    [InlineData(false, Alt, 660.60)]
    [InlineData(false, Ust, 5945.40)]
    [InlineData(true, Alt, 1651.50)]
    [InlineData(true, Ust, 14863.50)]
    public void Puan_indirimi_2026_tablosuyla_ayni(bool imalat, double pek, double beklenen)
    {
        var s = Secenek("05510", Kisi(), pek, TamIsyeri(imalat));
        Assert.Equal(SonucDurumu.Uygun, s.Durum);
        Assert.Equal((decimal)beklenen, s.Tutar);
    }

    [Theory]
    [InlineData(Alt, 7184.03)]
    [InlineData(Ust, 64656.23)]
    public void Kanun_06111_isveren_payinin_tamami(double pek, double beklenen)
    {
        var s = Secenek("06111", Kisi(), pek);
        Assert.Equal(SonucDurumu.Uygun, s.Durum);
        Assert.Equal((decimal)beklenen, s.Tutar);
        Assert.True(s.IlaveIstihdamGerekli);
    }

    [Theory]
    [InlineData(false, Alt, 7184.03)]
    [InlineData(false, Ust, 12468.83)]
    [InlineData(true, Ust, 20396.03)]
    public void Engelli_14857_alt_sinirdan_ve_puan_gercek_pekten(bool imalat, double pek, double beklenen)
    {
        var p = Kisi() with { Engelli = true };
        var s = Secenek("14857", p, pek, TamIsyeri(imalat));
        Assert.Equal(SonucDurumu.Uygun, s.Durum);
        Assert.Equal((decimal)beklenen, s.Tutar);
    }

    [Theory]
    [InlineData(Alt, 3922.31)]
    [InlineData(Ust, 35300.81)]
    public void Arge_5746_kalan_isveren_payinin_yarisi(double pek, double beklenen)
    {
        var p = Kisi() with { ArgePersoneli = true };
        var s = Secenek("05746", p, pek);
        Assert.Equal(SonucDurumu.Uygun, s.Durum);
        Assert.Equal((decimal)beklenen, s.Tutar);
        Assert.Equal(25, s.KalanSureAy); // Aralık 2026 → Aralık 2028
    }

    [Fact]
    public void Kanun_2828_tum_primler_alt_sinirdan_5_yil()
    {
        var p = Kisi() with { Kapsam2828 = true, IseGiris = new DateOnly(2022, 1, 10) };
        var s = Secenek("02828", p, Ust);
        Assert.Equal(SonucDurumu.Uygun, s.Durum);
        Assert.Equal(12799.13m, s.Tutar); // %38,75 × 33.030
        Assert.Equal(60 - 59, s.KalanSureAy);
    }

    [Fact]
    public void Dogrulanmamis_kural_uygun_sayilmaz()
    {
        var p = Kisi() with { SosyalYardimHanesi = true, IskurKayitli = true };
        var s = Secenek("03294", p, Alt);
        Assert.Equal(SonucDurumu.KontrolBekliyor, s.Durum);
        Assert.Contains(s.Gerekceler, g => g.Contains("doğrulanmadı", StringComparison.Ordinal));
    }

    [Fact]
    public void Eksik_veri_uygun_degil_kontrol_bekliyor()
    {
        var p = Kisi() with { OncekiAltiAyIssiz = null };
        var s = Secenek("06111", p, Alt);
        Assert.Equal(SonucDurumu.KontrolBekliyor, s.Durum);

        var i = TamIsyeri() with { Borc = BorcDurumu.Bilinmiyor };
        Assert.Equal(SonucDurumu.KontrolBekliyor, Secenek("05510", Kisi(), Alt, i).Durum);
    }

    [Fact]
    public void Borclu_isyeri_uygun_degil_ama_5746_brut_asgari_ucret_altini_kabul_eder()
    {
        var i = TamIsyeri() with { Borc = BorcDurumu.AsgariUcretAltinda };
        Assert.Equal(SonucDurumu.UygunDegil, Secenek("05510", Kisi(), Alt, i).Durum);
        Assert.Equal(SonucDurumu.Uygun, Secenek("05746", Kisi() with { ArgePersoneli = true }, Alt, i).Durum);
    }

    [Fact]
    public void Kanun_06111_suresi_dolunca_uygun_degil()
    {
        // 29 yaş üstü erkek, belgesiz, İŞKUR kayıtlı: 6 ay.
        var p = Kisi() with
        {
            Cinsiyet = Cinsiyet.Erkek,
            DogumTarihi = new DateOnly(1980, 1, 1),
            IskurKayitli = true,
            IseGiris = new DateOnly(2026, 3, 1),
        };
        var s = Secenek("06111", p, Alt);
        Assert.Equal(SonucDurumu.UygunDegil, s.Durum);
        Assert.Equal(0, s.KalanSureAy);
    }

    [Fact]
    public void Kadin_icin_belge_ve_iskur_bilinmese_de_en_kisa_sure_icinde_06111_uygun()
    {
        // Haziran 2026 girişli kadın, Aralık 2026: 6 ay geçti; en kısa süre 24 ay → en az 18 ay kalır.
        var p = Kisi() with { Belge = null, IskurKayitli = null };
        var s = Secenek("06111", p, Alt);
        Assert.Equal(SonucDurumu.Uygun, s.Durum);
        Assert.Equal(18, s.KalanSureAy);
        Assert.Contains(s.Gerekceler, g => g.Contains("en az 18 ay", StringComparison.Ordinal));
    }

    [Fact]
    public void Yasi_29_ustu_cinsiyeti_bilinmeyen_icin_06111_kontrol_bekler()
    {
        var p = Kisi() with { Cinsiyet = null, DogumTarihi = new DateOnly(1980, 1, 1), Belge = null, IskurKayitli = null };
        Assert.Equal(SonucDurumu.KontrolBekliyor, Secenek("06111", p, Alt).Durum);
    }

    [Fact]
    public void Ise_giris_penceresi_disinda_06111_uygun_degil()
    {
        var p = Kisi() with { IseGiris = new DateOnly(2011, 1, 1) };
        Assert.Equal(SonucDurumu.UygunDegil, Secenek("06111", p, Alt).Durum);
    }

    [Fact]
    public void Kaldirilan_tesvikler_hesaplanmaz_ve_listelenmez()
    {
        var kodlar = Hesap.Secenekler(Kisi(), Hizmet((decimal)Alt), TamIsyeri()).Select(s => s.Kod).ToList();
        Assert.DoesNotContain("06661", kodlar);
        Assert.DoesNotContain("27103", kodlar);
        Assert.Contains("06111", kodlar);
        Assert.All(MevzuatTohumu.Katalog.Where(t => t.Dogrulama == DogrulamaDurumu.Kaldirildi), t => Assert.False(t.Yururlukte(Aralik2026)));
    }

    [Fact]
    public void Ar_Ge_tesviki_2028_sonrasi_yururlukte_degil()
    {
        var t = MevzuatTohumu.Katalog.Single(t => t.Kod == "05746");
        Assert.True(t.Yururlukte(new Donem(2028, 12)));
        Assert.False(t.Yururlukte(new Donem(2029, 1)));
    }

    [Fact]
    public void Parametre_tarihe_gore_secilir()
    {
        var p = new ParametreTablosu(MevzuatTohumu.Parametreler);
        Assert.Equal(0.05m, p.Gerekli(ParametreAnahtari.Indirim5510ImalatDisi, new DateOnly(2025, 6, 1)).Deger);
        Assert.Equal(0.02m, p.Gerekli(ParametreAnahtari.Indirim5510ImalatDisi, new DateOnly(2026, 6, 1)).Deger);
        Assert.Throws<ParametreEksikException>(() => p.Gerekli(ParametreAnahtari.AsgariUcretBrutAylik, new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public void Dogrulanmamis_parametreyle_hesap_kontrol_bekler()
    {
        // 2025 asgari ücreti tabloda DOĞRULANMADI işaretli.
        var p = Kisi() with { Engelli = true };
        var s = Hesap.Secenekler(p, new HizmetBilgisi(new Donem(2025, 6), 30, 26005.50m, "1", null), TamIsyeri()).Single(x => x.Kod == "14857");
        Assert.Equal(SonucDurumu.KontrolBekliyor, s.Durum);
    }

    [Theory]
    [InlineData("5510", "05510")]
    [InlineData("05510", "05510")]
    [InlineData("00000", null)]
    [InlineData("", null)]
    [InlineData("6111", "06111")]
    public void Kanun_kodu_normallesir(string girdi, string? beklenen) => Assert.Equal(beklenen, TesvikHesaplayici.KanunKodu(girdi));

    [Theory]
    [InlineData("2026/05", 2026, 5)]
    [InlineData("202605", 2026, 5)]
    [InlineData("05/2026", 2026, 5)]
    [InlineData("2026-05", 2026, 5)]
    public void Donem_okunur(string metin, int yil, int ay)
    {
        Assert.True(Donem.TryParse(metin, out var d));
        Assert.Equal(new Donem(yil, ay), d);
    }
}
