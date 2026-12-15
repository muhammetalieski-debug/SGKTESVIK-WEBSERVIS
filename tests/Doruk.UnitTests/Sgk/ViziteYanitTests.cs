using Doruk.Domain.Sgk;
using Doruk.Integration.Sgk;

namespace Doruk.UnitTests.Sgk;

/// <summary>wsLogin yanıtının yorumlanması (kılavuzdaki sonuç kodları). Belirteçler sahtedir.</summary>
public sealed class ViziteYanitTests
{
    private static string Zarf(string icerik) =>
        $"""<soapenv:Envelope xmlns:soapenv="http://schemas.xmlsoap.org/soap/envelope/"><soapenv:Body><ns1:wsLoginResponse xmlns:ns1="http://service.com"><wsLoginReturn>{icerik}</wsLoginReturn></ns1:wsLoginResponse></soapenv:Body></soapenv:Envelope>""";

    [Theory]
    [InlineData("<sonucKod>0</sonucKod><sonucAciklama>Login başarılı</sonucAciklama><wsToken>sahte-belirtec</wsToken>", BaglantiSonucu.Basarili, null)]
    [InlineData("<sonucKod>0</sonucKod><sonucAciklama>Login başarılı</sonucAciklama><wsToken></wsToken>", BaglantiSonucu.SgkHatasi, "0")]
    [InlineData("<sonucKod>105</sonucKod><sonucAciklama>hatalı</sonucAciklama>", BaglantiSonucu.HataliKimlik, "105")]
    [InlineData("<sonucKod>102</sonucKod><sonucAciklama>Kullanıcı Kodu Boş Olamaz</sonucAciklama>", BaglantiSonucu.SgkHatasi, "102")]
    public void Sonuc_kodu_yorumlanir(string icerik, BaglantiSonucu beklenen, string? kod)
    {
        var s = ViziteBaglantiIstemcisi.Yorumla(new SgkHttpYaniti(200, Zarf(icerik)));
        Assert.Equal(beklenen, s.Sonuc);
        Assert.Equal(kod, s.SgkHataKodu);
    }

    [Fact]
    public void SOAP_hatasi_ve_okunamayan_yanit()
    {
        var fault = ViziteBaglantiIstemcisi.Yorumla(new SgkHttpYaniti(500,
            """<soapenv:Envelope xmlns:soapenv="http://schemas.xmlsoap.org/soap/envelope/"><soapenv:Body><soapenv:Fault><faultcode>soapenv:Server</faultcode><faultstring>hata</faultstring></soapenv:Fault></soapenv:Body></soapenv:Envelope>"""));
        Assert.Equal(BaglantiSonucu.SgkHatasi, fault.Sonuc);
        Assert.Null(fault.SgkHataKodu);

        Assert.Equal(BaglantiSonucu.ErisimHatasi, ViziteBaglantiIstemcisi.Yorumla(new SgkHttpYaniti(200, "<html>bakım")).Sonuc);
        Assert.Equal(BaglantiSonucu.ErisimHatasi, ViziteBaglantiIstemcisi.Yorumla(SgkHttpYaniti.Erisilemedi).Sonuc);
        Assert.Equal(BaglantiSonucu.ErisimHatasi, ViziteBaglantiIstemcisi.Yorumla(new SgkHttpYaniti(503, "x")).Sonuc);
    }

    [Fact]
    public void Belirtec_log_icin_gizlenir()
    {
        var gizli = ViziteBaglantiIstemcisi.BelirteciGizle(Zarf("<sonucKod>0</sonucKod><wsToken>sahte-belirtec</wsToken>"));
        Assert.DoesNotContain("sahte-belirtec", gizli, StringComparison.Ordinal);
        Assert.Contains("<sonucKod>0</sonucKod>", gizli, StringComparison.Ordinal);
        Assert.Null(ViziteBaglantiIstemcisi.BelirteciGizle("bozuk <wsToken>sahte-belirtec"));
    }
}
