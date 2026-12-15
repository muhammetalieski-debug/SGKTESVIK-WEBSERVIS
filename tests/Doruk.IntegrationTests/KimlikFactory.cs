using Doruk.Api.Guvenlik;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Doruk.IntegrationTests;

/// <summary>Gerçek kimlik doğrulama (Identity + çerez) ile API. İlk süper yönetici yapılandırmadan oluşturulur.</summary>
public sealed class KimlikFactory(
    PostgresFixture pg,
    bool superTotpZorunlu,
    IReadOnlyDictionary<string, string>? ayarlar = null,
    Action<IServiceCollection>? servisler = null) : WebApplicationFactory<Program>
{
    public const string SuperEposta = "super@doruk.test";
    public const string SuperGeciciParola = "Gecici-Parola-2026";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Doruk", pg.AppConnectionString);
        builder.UseSetting("ConnectionStrings:DorukAdmin", pg.AdminConnectionString);
        builder.UseSetting("Kasa:Saglayici", "Yerel");
        builder.UseSetting("Kasa:Yerel:Anahtar", pg.KasaAnahtari);
        builder.UseSetting("Kurulum:IlkYonetici:Eposta", SuperEposta);
        builder.UseSetting("Kurulum:IlkYonetici:Parola", SuperGeciciParola);
        builder.UseSetting("Guvenlik:SuperYoneticiTotpZorunlu", superTotpZorunlu ? "true" : "false");
        foreach (var (anahtar, deger) in ayarlar ?? new Dictionary<string, string>())
        {
            builder.UseSetting(anahtar, deger);
        }

        if (servisler is not null)
        {
            builder.ConfigureTestServices(servisler);
        }
    }

    /// <summary>Çerezleri tutan, CSRF başlığını gönderen istemci (tarayıcı gibi).</summary>
    public HttpClient Tarayici()
    {
        var c = CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true, AllowAutoRedirect = false });
        c.DefaultRequestHeaders.Add(CsrfKorumasiMiddleware.Baslik, "1");
        return c;
    }
}
