using Doruk.Application.Tesvik;
using Doruk.Domain.Ortak;
using Doruk.Domain.Tesvik;

namespace Doruk.UnitTests.Tesvik;

/// <summary>İş kazası bildirim süresi (5510 m.13: kazadan sonraki 3 iş günü; cumartesi/pazar sayılmaz).</summary>
public sealed class IsKazasiSureTests
{
    [Theory]
    [InlineData("2026-12-10", "2026-12-15")] // perşembe → cuma, pazartesi, salı
    [InlineData("2026-12-14", "2026-12-17")] // pazartesi → salı, çarşamba, perşembe
    [InlineData("2026-12-12", "2026-12-16")] // cumartesi → pazartesi, salı, çarşamba
    [InlineData("2026-12-11", "2026-12-16")] // cuma → pazartesi, salı, çarşamba
    public void Son_bildirim_gunu_hafta_sonunu_atlar(string kaza, string beklenen) =>
        Assert.Equal(DateOnly.Parse(beklenen, System.Globalization.CultureInfo.InvariantCulture),
            IsKazasiService.SonBildirimGunu(DateOnly.Parse(kaza, System.Globalization.CultureInfo.InvariantCulture), 3));

    [Fact]
    public void Is_gunu_farki_hafta_sonunu_saymaz() =>
        Assert.Equal(3, IsKazasiService.IsGunuFarki(new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 16)));

    [Fact]
    public void Agir_kaza_olum_ve_surekli_is_goremezliktir()
    {
        var zaman = new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
        Assert.True(new IsKazasi(Guid.NewGuid(), Guid.NewGuid(), null, zaman, "Olum", null, zaman).Agir);
        Assert.True(new IsKazasi(Guid.NewGuid(), Guid.NewGuid(), null, zaman, "SurekliIsGoremezlik", null, zaman).Agir);
        Assert.False(new IsKazasi(Guid.NewGuid(), Guid.NewGuid(), null, zaman, "GeciciIsGoremezlik", null, zaman).Agir);
        Assert.Throws<DomainException>(() => new IsKazasi(Guid.NewGuid(), Guid.NewGuid(), null, zaman.AddDays(1), "Olum", null, zaman));
    }

    [Fact]
    public void Borc_tutari_ve_donemi_denetlenir()
    {
        var zaman = DateTimeOffset.UtcNow;
        Assert.Throws<DomainException>(() => new SgkBorcKaydi(Guid.NewGuid(), Guid.NewGuid(), "Prim", 0m, new DateOnly(2026, 1, 31), "ELLE", null, zaman));
        Assert.Throws<DomainException>(() => new SgkBorcKaydi(Guid.NewGuid(), Guid.NewGuid(), "Yok", 5m, new DateOnly(2026, 1, 31), "ELLE", null, zaman));
        var b = new SgkBorcKaydi(Guid.NewGuid(), Guid.NewGuid(), "Prim", 10.555m, new DateOnly(2026, 1, 31), "EXCEL", null, zaman);
        Assert.Equal(10.56m, b.Tutar);
        Assert.Throws<DomainException>(() => b.Guncelle("Prim", 5m, new DateOnly(2026, 1, 31), 202613, false, null, null, zaman));
        Assert.Equal("1234567890123456789012300", BorcService.AnaIsverenAnahtari("12345678901234567890123001") + "00");
    }
}
