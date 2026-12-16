using Doruk.RuleEngine.Tesvik;

namespace Doruk.UnitTests.Tesvik;

/// <summary>İşyeri bazındaki destekler: asgari ücret desteği ve 4447 Ek 4.</summary>
public sealed class IsyeriDestegiTests
{
    private static readonly Donem Aralik2026 = new(2026, 12);

    private static readonly EnAvantajliTesvik Motor =
        new(new TesvikHesaplayici(new ParametreTablosu(MevzuatTohumu.Parametreler), MevzuatTohumu.Katalog));

    private static PersonelDonemGirdisi Girdi(decimal? oncekiYilGunlukPek) => new(
        new PersonelBilgisi { PersonelId = Guid.NewGuid(), OncekiYilEnDusukGunlukPek = oncekiYilGunlukPek },
        new HizmetBilgisi(Aralik2026, 30, 33030m, "1", "05510"));

    private static IsyeriDestegi Destek(string kod, IsyeriBilgisi i, params PersonelDonemGirdisi[] g) =>
        Motor.IsyeriDestekleri(Aralik2026, i, g).Single(d => d.Kod == kod);

    private static IsyeriBilgisi CokTehlikeli(DateOnly? baslangic) => TesvikHesaplayiciTests.TamIsyeri() with
    {
        Tehlike = TehlikeSinifi.CokTehlikeli,
        IsverenCokTehlikeliCalisan = 25,
        AgirIsKazasiSon3Yil = false,
        IsgKatipSozlesmesi = true,
        Ek4Baslangic = baslangic,
    };

    [Fact]
    public void Asgari_ucret_destegi_esik_altindaki_personel_icin_gun_basina_hesaplanir()
    {
        var d = Destek("AUD", TesvikHesaplayiciTests.TamIsyeri(), Girdi(1100m), Girdi(1100m), Girdi(2000m));
        Assert.Equal(SonucDurumu.Uygun, d.Durum);
        Assert.Equal(2, d.KapsananPersonel);
        Assert.Equal(Math.Round(60 * 42.33m, 2), d.Tutar);
    }

    [Fact]
    public void Onceki_yil_PEK_bilinmiyorsa_asgari_ucret_destegi_kontrol_bekler()
    {
        var d = Destek("AUD", TesvikHesaplayiciTests.TamIsyeri(), Girdi(null), Girdi(1100m));
        Assert.Equal(SonucDurumu.KontrolBekliyor, d.Durum);
    }

    [Fact]
    public void Esik_altinda_personel_yoksa_asgari_ucret_destegi_uygun_degil()
    {
        var d = Destek("AUD", TesvikHesaplayiciTests.TamIsyeri(), Girdi(2000m));
        Assert.Equal(SonucDurumu.UygunDegil, d.Durum);
        Assert.Equal(0m, d.Tutar);
    }

    [Fact]
    public void Ek4_baslangic_tarihi_girilmemisse_kontrol_bekler()
    {
        Assert.Equal(SonucDurumu.KontrolBekliyor, Destek("4447EK4", CokTehlikeli(null), Girdi(2000m)).Durum);
    }

    [Theory]
    [InlineData("2026-01-01", SonucDurumu.Uygun)]
    [InlineData("2027-01-01", SonucDurumu.UygunDegil)]
    [InlineData("2023-01-01", SonucDurumu.UygunDegil)]
    public void Ek4_yalniz_baslangictan_itibaren_uc_yil_uygulanir(string baslangic, SonucDurumu beklenen)
    {
        var d = Destek("4447EK4", CokTehlikeli(DateOnly.Parse(baslangic, System.Globalization.CultureInfo.InvariantCulture)), Girdi(2000m));
        Assert.Equal(beklenen, d.Durum);
        if (beklenen == SonucDurumu.Uygun)
        {
            Assert.Equal(Math.Round(33030m * 0.01m, 2), d.Tutar);
        }
    }
}
