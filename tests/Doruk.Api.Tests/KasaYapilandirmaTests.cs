using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Doruk.Api.Tests;

/// <summary>Kasa yapılandırması hatalıysa uygulama başlamaz.</summary>
public sealed class KasaYapilandirmaTests
{
    [Theory]
    [InlineData("Production", "Yerel", "")]
    [InlineData("Staging", "Yerel", "")]
    [InlineData("Production", "", "Host=127.0.0.1;Database=yok")]
    [InlineData("Development", "", "Host=127.0.0.1;Database=yok")]
    [InlineData("Production", "Vault", "")]
    public void Hatali_kasa_yapilandirmasinda_uygulama_baslamaz(string ortam, string saglayici, string baglanti)
    {
        using var factory = new Fabrika(ortam, saglayici, baglanti);

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        var hata = ex;
        while (hata is not InvalidOperationException && hata.InnerException is not null)
        {
            hata = hata.InnerException;
        }

        Assert.IsType<InvalidOperationException>(hata);
        Assert.Contains("Kasa", hata.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Gelistirmede_yerel_kasa_kabul_edilir()
    {
        using var factory = new Fabrika("Development", "Yerel", "", Convert.ToBase64String(new byte[32]));

        using var c = factory.CreateClient();
        Assert.NotNull(c);
    }

    private sealed class Fabrika(string ortam, string saglayici, string baglanti, string? yerelAnahtar = null) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(ortam);
            builder.UseSetting("ConnectionStrings:Doruk", baglanti);
            builder.UseSetting("Veritabani:OtomatikMigration", "false");
            builder.UseSetting("Kasa:Saglayici", saglayici);
            builder.UseSetting("Kasa:Yerel:Anahtar", yerelAnahtar ?? string.Empty);
        }
    }
}
