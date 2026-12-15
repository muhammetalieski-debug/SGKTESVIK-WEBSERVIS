using Doruk.Infrastructure.Loglama;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Doruk.UnitTests.Loglama;

/// <summary>Log maskeleme. Tüm TC numaraları, şifreler ve belirteçler sahtedir.</summary>
public sealed class LogMaskeleyiciTests
{
    private const string SahteTc = "10000000146";

    [Theory]
    [InlineData("TC: 10000000146 ile giriş", "TC: [TC] ile giriş")]
    [InlineData("tc=10000000146;", "tc=[TC];")]
    [InlineData("\"tckn\":\"10000000146\"", "\"tckn\":\"***\"")]
    [InlineData("Host=db;Username=doruk_app;Password=Sahte-Parola-1;Database=x", "Host=db;Username=doruk_app;Password=***;Database=x")]
    [InlineData("{\\\"parola\\\":\\\"Sahte-Parola-2\\\"}", "{\\\"parola\\\":\\\"***\\\"}")]
    [InlineData("sifre: Sahte3", "sifre: ***")]
    [InlineData("Authorization: Bearer abc.def-ghi", "Authorization: Bearer ***")]
    [InlineData("X-Vault-Token: hvs.sahtesahtesahtesahte", "X-Vault-Token: ***")]
    [InlineData("anahtar hvs.sahtesahtesahtesahte geçersiz", "anahtar hvs.*** geçersiz")]
    [InlineData("sarili=vault:v1:QUJDREVGR0hJSktMTU5PUA==", "sarili=vault:v1:***")]
    [InlineData("deger dk1:AQAAAAEAAAAAAAAAAAAAAAAAAAAAAAAA kaydedildi", "deger dk1:*** kaydedildi")]
    [InlineData("<sonucKod>0</sonucKod><wsToken>sahte-oturum</wsToken>", "<sonucKod>0</sonucKod><wsToken>***</wsToken>")]
    public void Icerik_maskelenir(string girdi, string beklenen) => Assert.Equal(beklenen, LogMaskeleyici.Maskele(girdi));

    [Theory]
    [InlineData("Korelasyon 0a1b2c3d4e5f60718293a4b5c6d7e8f9")]
    [InlineData("İşyeri sicil 21234010212345670060123000")]
    [InlineData("Telefon 05321234567")]
    [InlineData("Sayı 123456789012")]
    [InlineData("Kimlik 0198c3a2-1234-7abc-8def-012345678901")]
    [InlineData("PasswordMismatch hatası")]
    public void Hassas_olmayan_icerik_degismez(string girdi) => Assert.Equal(girdi, LogMaskeleyici.Maskele(girdi));

    [Fact]
    public void Xml_sifre_ve_kimlik_ogeleri_maskelenir()
    {
        var xml = $"""
            <soap:Body><ns:viziteGonder><ns:kullaniciAdi>{SahteTc}</ns:kullaniciAdi><ns:isyeriSifresi tip="a">Sahte-Isyeri-4</ns:isyeriSifresi>
            <tcKimlikNo>{SahteTc}</tcKimlikNo><raporTakipNo>123</raporTakipNo></ns:viziteGonder></soap:Body>
            """;
        var m = LogMaskeleyici.Maskele(xml)!;
        Assert.DoesNotContain(SahteTc, m, StringComparison.Ordinal);
        Assert.DoesNotContain("Sahte-Isyeri-4", m, StringComparison.Ordinal);
        Assert.Contains("<ns:kullaniciAdi>***</ns:kullaniciAdi>", m, StringComparison.Ordinal);
        Assert.Contains("<raporTakipNo>123</raporTakipNo>", m, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Parola", true)]
    [InlineData("SistemSifresi", true)]
    [InlineData("şifre", true)]
    [InlineData("KullaniciAdi", true)]
    [InlineData("TCKN", true)]
    [InlineData("tc", true)]
    [InlineData("TcKimlikNo", true)]
    [InlineData("ConnectionString", true)]
    [InlineData("VaultToken", true)]
    [InlineData("KullaniciId", false)]
    [InlineData("Islem", false)]
    [InlineData("Etc", false)]
    [InlineData("CorrelationId", false)]
    public void Hassas_alan_adlari(string ad, bool hassas) => Assert.Equal(hassas, LogMaskeleyici.HassasAlan(ad));

    [Fact]
    public void Zenginlestirici_ve_bicimleyici_ozellikleri_ic_ice_nesneleri_ve_istisnayi_maskeler()
    {
        using var sink = new YakalayiciSink();
        using (var logger = new LoggerConfiguration().Enrich.With<HassasAlanZenginlestirici>().WriteTo.Sink(sink).CreateLogger())
        {
            var ex = new InvalidOperationException("Bağlantı hatası: Host=db;Password=Sahte-Parola-5");
            logger.Error(
                ex,
                "Kullanıcı {@Istek} için {Not} / {Sifre}",
                new { Eposta = "kisi@ornek.test", Parola = "Sahte-Parola-6", Liste = new[] { $"tc {SahteTc}" } },
                $"TC {SahteTc} denendi",
                "Sahte-Parola-7");
        }

        var cikti = sink.Metin;
        foreach (var gizli in new[] { SahteTc, "Sahte-Parola-5", "Sahte-Parola-6", "Sahte-Parola-7" })
        {
            Assert.DoesNotContain(gizli, cikti, StringComparison.Ordinal);
        }

        Assert.Contains("[TC]", cikti, StringComparison.Ordinal);
        Assert.Contains("Password=***", cikti, StringComparison.Ordinal);
    }

    private sealed class YakalayiciSink : ILogEventSink, IDisposable
    {
        private readonly MaskeliJsonFormatter bicim = new();
        private readonly StringWriter yazici = new();

        public string Metin => yazici.ToString();

        public void Emit(LogEvent logEvent) => bicim.Format(logEvent, yazici);

        public void Dispose() => yazici.Dispose();
    }
}
