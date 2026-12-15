using Doruk.Domain.Isyerleri;
using Doruk.Domain.Ortak;

namespace Doruk.UnitTests;

/// <summary>Sicil numaraları sahtedir; gerçek bir işyerine ait değildir.</summary>
public sealed class SicilNoTests
{
    // mahiyet 2 | iş kolu 1234 | yeni ünite 01 | eski ünite 02 | sıra 1234567 | il 006 | ilçe 01 | kontrol 23 | alt işveren 000
    private const string Asil = "21234010212345670060123000";
    private const string Taseron = "21234010212345670060123005";

    [Fact]
    public void Bilesenlerine_dogru_ayrilir()
    {
        var s = SicilNo.Parse(Asil);

        Assert.Equal("2", s.Mahiyet);
        Assert.Equal("1234", s.IsKolu);
        Assert.Equal("01", s.YeniUnite);
        Assert.Equal("02", s.EskiUnite);
        Assert.Equal("1234567", s.SiraNo);
        Assert.Equal("006", s.IlKodu);
        Assert.Equal("01", s.IlceKodu);
        Assert.Equal("23", s.KontrolNo);
        Assert.Equal("000", s.AltIsverenNo);
        Assert.False(s.AltIsverenMi);
    }

    [Fact]
    public void Muhtasar_anahtari_unite_sira_il_ve_alt_isveren_nodan_olusur()
    {
        var s = SicilNo.Parse(Taseron);

        Assert.Equal("01" + "02" + "1234567" + "006" + "005", s.MuhtasarAnahtari);
        Assert.Equal(17, s.MuhtasarAnahtari.Length);
    }

    [Fact]
    public void Alt_isveren_no_000_degilse_taseron_sayilir() => Assert.True(SicilNo.Parse(Taseron).AltIsverenMi);

    [Theory]
    [InlineData("2 1234 01 02 1234567 006 01 23 000")]
    [InlineData("2-1234-01-02-1234567-006-01-23-000")]
    [InlineData(" 21234010212345670060123000 ")]
    public void Bosluk_ve_ayiricilar_temizlenir(string girdi) => Assert.Equal(Asil, SicilNo.Parse(girdi).Deger);

    [Fact]
    public void Bicimli_gosterim_bilesenleri_bosluklu_verir() =>
        Assert.Equal("2 1234 01 02 1234567 006 01 23 000", SicilNo.Parse(Asil).Bicimli);

    [Theory]
    [InlineData(null, "boş")]
    [InlineData("", "boş")]
    [InlineData("2123401021234567006012300", "26 haneli")]
    [InlineData("212340102123456700601230001", "26 haneli")]
    [InlineData("2123401021234567006012300A", "rakam")]
    [InlineData("21234010212345670000123000", "il kodu")]
    [InlineData("21234010200000000060123000", "sıra numarası")]
    public void Gecersiz_sicil_reddedilir(string? girdi, string beklenenMesajParcasi)
    {
        Assert.False(SicilNo.TryParse(girdi, out _, out var hata));
        Assert.Contains(beklenenMesajParcasi, hata, StringComparison.Ordinal);
        Assert.Throws<DomainException>(() => SicilNo.Parse(girdi));
    }
}
