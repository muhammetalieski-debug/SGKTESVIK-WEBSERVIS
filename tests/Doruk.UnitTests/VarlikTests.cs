using Doruk.Application.Ortak;
using Doruk.Domain.Isyerleri;
using Doruk.Domain.Kiracilar;
using Doruk.Domain.Ortak;

namespace Doruk.UnitTests;

public sealed class VarlikTests
{
    [Theory]
    [InlineData("1234567890")]
    [InlineData("12345678901")]
    [InlineData("123 456 78 90")]
    public void Sirket_vergi_no_10_veya_11_hane_kabul_eder(string vn) =>
        Assert.Matches("^[0-9]{10,11}$", new Company(Guid.NewGuid(), "Örnek A.Ş.", vn).VergiNo);

    [Theory]
    [InlineData("123456789")]
    [InlineData("123456789012")]
    [InlineData("12345678ab")]
    public void Sirket_gecersiz_vergi_no_reddeder(string vn) =>
        Assert.Throws<DomainException>(() => new Company(Guid.NewGuid(), "Örnek A.Ş.", vn));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Bos_unvan_reddedilir(string unvan) =>
        Assert.Throws<DomainException>(() => new Company(Guid.NewGuid(), unvan, "1234567890"));

    [Fact]
    public void Kiraci_tanimsiz_tip_reddedilir() =>
        Assert.Throws<DomainException>(() => new Tenant("Büro", (TenantType)42));

    [Fact]
    public void Isyeri_taseron_isaretini_sicilden_alir()
    {
        var w = new Workplace(Guid.NewGuid(), Guid.NewGuid(), SicilNo.Parse("21234010212345670060123005"), "Şantiye");

        Assert.True(w.AltIsverenMi);
        Assert.Equal("0102123456700600" + "5", w.MuhtasarAnahtari);
    }

    [Theory]
    [InlineData(0, 0, 1, 1)]
    [InlineData(3, 500, 3, 200)]
    [InlineData(2, 50, 2, 50)]
    public void Sayfa_istegi_sinirlara_sikistirilir(int sayfa, int boyut, int beklenenSayfa, int beklenenBoyut)
    {
        var i = new SayfaIstegi(sayfa, boyut);

        Assert.Equal(beklenenSayfa, i.GecerliSayfa);
        Assert.Equal(beklenenBoyut, i.GecerliBoyut);
        Assert.Equal((beklenenSayfa - 1) * beklenenBoyut, i.Atla);
    }
}
