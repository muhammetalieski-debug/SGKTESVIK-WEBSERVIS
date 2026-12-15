using System.Net;
using Doruk.Domain.Sgk;
using Doruk.Integration.Sgk;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace Doruk.UnitTests.Sgk;

public sealed class SgkBaglantiDurumuTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Iki_hatali_kimlikten_sonra_kilitlenir_bilgi_degisince_acilir()
    {
        var d = new SgkBaglantiDurumu(Guid.NewGuid(), Guid.NewGuid(), SgkServisi.Vizite);
        var kimlik = T0.AddDays(-1);

        d.DenemeBaslat(T0, kimlik);
        d.SonucYaz(BaglantiSonucu.HataliKimlik, "105", T0);
        Assert.False(d.Kilitli(kimlik));

        d.DenemeBaslat(T0.AddMinutes(2), kimlik);
        d.SonucYaz(BaglantiSonucu.HataliKimlik, "105", T0.AddMinutes(2));
        Assert.True(d.Kilitli(kimlik));

        var yeniKimlik = T0.AddMinutes(3);
        Assert.False(d.Kilitli(yeniKimlik));
        d.DenemeBaslat(T0.AddMinutes(4), yeniKimlik);
        Assert.Equal(0, d.ArdisikHataliKimlik);
        Assert.Null(d.KilitZamani);
    }

    [Theory]
    [InlineData(BaglantiSonucu.ErisimHatasi)]
    [InlineData(BaglantiSonucu.SgkHatasi)]
    public void Kimlik_disi_hatalar_sayaci_degistirmez(BaglantiSonucu sonuc)
    {
        var d = new SgkBaglantiDurumu(Guid.NewGuid(), Guid.NewGuid(), SgkServisi.Vizite);
        d.SonucYaz(BaglantiSonucu.HataliKimlik, "105", T0);
        d.SonucYaz(sonuc, null, T0);
        Assert.Equal(1, d.ArdisikHataliKimlik);
        d.SonucYaz(BaglantiSonucu.Basarili, null, T0);
        Assert.Equal(0, d.ArdisikHataliKimlik);
    }
}

/// <summary>Dayanıklılık hattı: hatalı şifre (HTTP 500) yeniden denenmez, geçici hata en fazla iki kez denenir.</summary>
public sealed class SgkDayaniklilikTests
{
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, 1)]
    [InlineData(HttpStatusCode.OK, 1)]
    [InlineData(HttpStatusCode.Unauthorized, 1)]
    [InlineData(HttpStatusCode.ServiceUnavailable, 3)]
    [InlineData(HttpStatusCode.BadGateway, 3)]
    public async Task Yalnizca_gecici_hatalar_yeniden_denenir(HttpStatusCode durum, int beklenenIstek)
    {
        var isleyici = new SayanIsleyici(() => new HttpResponseMessage(durum));
        using var sp = Servisler(isleyici);
        var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient(SgkHttp.IstemciAdi(SgkServisi.Vizite));
        using var istek = new HttpRequestMessage(HttpMethod.Post, "giris");

        var y = await SgkHttp.GonderAsync(http, istek, CancellationToken.None);

        Assert.Equal((int)durum, y.Durum);
        Assert.Equal(beklenenIstek, isleyici.Sayi);
    }

    [Fact]
    public async Task Ag_hatasi_istisna_yerine_erisilemedi_doner()
    {
        var isleyici = new SayanIsleyici(() => throw new HttpRequestException("bağlantı reddedildi"));
        using var sp = Servisler(isleyici);
        var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient(SgkHttp.IstemciAdi(SgkServisi.Vizite));
        using var istek = new HttpRequestMessage(HttpMethod.Post, "giris");

        var y = await SgkHttp.GonderAsync(http, istek, CancellationToken.None);

        Assert.False(y.Ulasildi);
        Assert.Equal(1 + SgkHttp.AzamiYenidenDeneme, isleyici.Sayi);
    }

    private static ServiceProvider Servisler(SayanIsleyici isleyici)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sgk:Vizite:Adres"] = "http://sahte-sgk.test/",
        }).Build();
        var s = new ServiceCollection();
        s.AddDorukSgk(config);
        s.Configure<HttpClientFactoryOptions>(SgkHttp.IstemciAdi(SgkServisi.Vizite),
            o => o.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = isleyici));
        return s.BuildServiceProvider();
    }

    private sealed class SayanIsleyici(Func<HttpResponseMessage> yanit) : HttpMessageHandler
    {
        private int _sayi;

        public int Sayi => _sayi;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _sayi);
            return Task.FromResult(yanit());
        }
    }
}
