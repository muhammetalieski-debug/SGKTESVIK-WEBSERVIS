using System.Security.Cryptography;
using System.Text;
using Doruk.Application.Kasa;
using Doruk.Infrastructure.Kasa;

namespace Doruk.UnitTests.Kasa;

public sealed class GizliVeriBicimiTests
{
    private static readonly byte[] Anahtar = RandomNumberGenerator.GetBytes(32);
    private static readonly Guid FirmaA = Guid.CreateVersion7();
    private static readonly Guid FirmaB = Guid.CreateVersion7();
    private const string Sahte = "Sahte-Sifre-123!";

    [Fact]
    public void Sifrelenen_deger_ayni_baglamla_cozulur_ve_duz_metni_icermez()
    {
        var s = GizliVeriBicimi.Sifrele(Anahtar, 3, FirmaA, "isyeri/1/sgk/SistemSifresi", Encoding.UTF8.GetBytes(Sahte));

        Assert.Equal(3, GizliVeriBicimi.Surum(s));
        Assert.DoesNotContain(Sahte, Encoding.UTF8.GetString(s), StringComparison.Ordinal);
        Assert.Equal(Sahte, Encoding.UTF8.GetString(GizliVeriBicimi.Coz(Anahtar, FirmaA, "isyeri/1/sgk/SistemSifresi", s)));
    }

    [Fact]
    public void Ayni_deger_her_seferinde_farkli_sifrelenir()
    {
        var a = GizliVeriBicimi.Sifrele(Anahtar, 1, FirmaA, "b", Encoding.UTF8.GetBytes(Sahte));
        var b = GizliVeriBicimi.Sifrele(Anahtar, 1, FirmaA, "b", Encoding.UTF8.GetBytes(Sahte));

        Assert.NotEqual(a, b);
    }

    [Fact]
    public void Tek_bayti_degisen_veri_reddedilir()
    {
        var s = GizliVeriBicimi.Sifrele(Anahtar, 1, FirmaA, "b", Encoding.UTF8.GetBytes(Sahte));
        for (var i = 5; i < s.Length; i++)
        {
            var bozuk = (byte[])s.Clone();
            bozuk[i] ^= 0x01;
            Assert.Throws<GizliVeriException>(() => GizliVeriBicimi.Coz(Anahtar, FirmaA, "b", bozuk));
        }
    }

    [Theory]
    [InlineData("isyeri/2/sgk/SistemSifresi")] // başka işyeri
    [InlineData("isyeri/1/sgk/IsyeriSifresi")] // başka alan
    public void Baska_kayda_veya_alana_kopyalanan_deger_cozulemez(string baskaBaglam)
    {
        var s = GizliVeriBicimi.Sifrele(Anahtar, 1, FirmaA, "isyeri/1/sgk/SistemSifresi", Encoding.UTF8.GetBytes(Sahte));

        Assert.Throws<GizliVeriException>(() => GizliVeriBicimi.Coz(Anahtar, FirmaA, baskaBaglam, s));
    }

    [Fact]
    public void Baska_firmaya_kopyalanan_deger_cozulemez()
    {
        var s = GizliVeriBicimi.Sifrele(Anahtar, 1, FirmaA, "b", Encoding.UTF8.GetBytes(Sahte));

        Assert.Throws<GizliVeriException>(() => GizliVeriBicimi.Coz(Anahtar, FirmaB, "b", s));
        Assert.Throws<GizliVeriException>(() => GizliVeriBicimi.Coz(Anahtar, null, "b", s));
    }

    [Fact]
    public void Yanlis_anahtarla_cozulemez_ve_hata_mesaji_veri_icermez()
    {
        var s = GizliVeriBicimi.Sifrele(Anahtar, 1, FirmaA, "b", Encoding.UTF8.GetBytes(Sahte));

        var ex = Assert.Throws<GizliVeriException>(() => GizliVeriBicimi.Coz(RandomNumberGenerator.GetBytes(32), FirmaA, "b", s));
        Assert.DoesNotContain(Sahte, ex.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Taninmayan_bicim_reddedilir()
    {
        Assert.Throws<GizliVeriException>(() => GizliVeriBicimi.Surum(new byte[40]));
        Assert.Throws<GizliVeriException>(() => GizliVeriBicimi.Surum([1, 2, 3]));
    }

    [Fact]
    public async Task Yerel_kasa_sarar_ve_acar_baska_anahtarla_acamaz()
    {
        var kasa = new YerelAnahtarKasasi(RandomNumberGenerator.GetBytes(32));
        var dek = RandomNumberGenerator.GetBytes(32);

        var sarili = await kasa.SarAsync(dek, default);
        Assert.Equal(dek, await kasa.AcAsync(sarili, default));
        Assert.Equal(dek, await ((IAnahtarKasasi)kasa).YenidenSarAsync(sarili, default) is var y ? await kasa.AcAsync(y, default) : null);

        var baska = new YerelAnahtarKasasi(RandomNumberGenerator.GetBytes(32));
        await Assert.ThrowsAsync<GizliVeriException>(() => baska.AcAsync(sarili, default));
    }

    [WindowsFact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public async Task Dpapi_sarar_ve_acar()
    {
        var kasa = new DpapiAnahtarKasasi("Doruk.Test");
        var dek = RandomNumberGenerator.GetBytes(32);

        var sarili = await kasa.SarAsync(dek, default);
        Assert.NotEqual(dek, sarili);
        Assert.Equal(dek, await kasa.AcAsync(sarili, default));
        await Assert.ThrowsAsync<GizliVeriException>(() => new DpapiAnahtarKasasi("baska-entropi").AcAsync(sarili, default));
    }
}
