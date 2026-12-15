using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Doruk.Infrastructure.Vizite;
using Doruk.Integration.Sgk;
using Microsoft.Extensions.DependencyInjection;
using static Doruk.IntegrationTests.KimlikYardim;

namespace Doruk.IntegrationTests.Sgk;

/// <summary>Ana sayfa özeti ve işyeri durum listesi. Tüm TC ve şifreler sahtedir.</summary>
[Collection(PostgresTestGrubu.Ad)]
public sealed class PanelTests(PostgresFixture pg) : IAsyncLifetime, IDisposable
{
    private const string SahteTc = "10000000146";
    private readonly SahteSgkSunucusu _sunucu = new();
    private KimlikFactory? _factory;

    private KimlikFactory F => _factory ??= new KimlikFactory(
        pg,
        superTotpZorunlu: false,
        new Dictionary<string, string> { ["Sgk:Vizite:Etkin"] = "true", ["Sgk:Vizite:Adres"] = "http://sahte-sgk.test/" },
        s => s.AddHttpClient(SgkHttp.IstemciAdi(Doruk.Domain.Sgk.SgkServisi.Vizite)).ConfigurePrimaryHttpMessageHandler(_sunucu.Isleyici));

    public Task InitializeAsync() => HazirlaAsync(F);

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _factory?.Dispose();

    [Fact]
    public async Task Ozet_ve_isyeri_listesi_sayilari_dogru_verir_sifre_ve_kod_dondurmez()
    {
        var (_, yonetici) = await KiraciVeYonetici(F);
        var vkn = VergiNo();
        var csv = $"""
            Şirket Unvanı;Vergi No;İşyeri Sicil No;İşyeri Unvanı;Kullanıcı Kodu;Ek Kod;İşyeri Şifresi;Sistem Şifresi
            Panel Ltd;{vkn};{Sicil()};Raporlu;{SahteTc};50;{SahteSgkSunucusu.DogruSifre};
            ;{vkn};{Sicil()};Hatalı Şifre;{SahteTc};51;Sahte-Yanlis-Sifre;
            ;{vkn};{Sicil()};Bilgisiz;;;;
            """;
        var icerik = new MultipartFormDataContent();
        var dosya = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        dosya.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        icerik.Add(dosya, "dosya", "isyerleri.csv");
        Assert.Equal(HttpStatusCode.OK, (await yonetici.PostAsync(U("/api/v1/ice-aktarma/isyerleri?kaydet=true"), icerik)).StatusCode);

        var bos = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/panel/ozet"));
        Assert.Equal(3, bos.GetProperty("isyeriSayisi").GetInt32());
        Assert.Equal(3, bos.GetProperty("vizite").GetProperty("denenmedi").GetInt32());
        Assert.Equal(JsonValueKind.Null, bos.GetProperty("sonSorgu").ValueKind);

        Assert.Equal(HttpStatusCode.Accepted, (await yonetici.PostAsJsonAsync(U("/api/v1/vizite/sorgular"), new { })).StatusCode);
        await F.Services.GetRequiredService<ViziteSorguKuyrugu>().TurAsync(default);

        var o = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/panel/ozet"));
        Assert.Equal(1, o.GetProperty("sirketSayisi").GetInt32());
        Assert.Equal(2, o.GetProperty("kimlikTamam").GetInt32());
        Assert.Equal(1, o.GetProperty("kimlikEksik").GetInt32());
        var v = o.GetProperty("vizite");
        Assert.Equal(1, v.GetProperty("basarili").GetInt32());
        Assert.Equal(1, v.GetProperty("hataliKimlik").GetInt32());
        Assert.Equal(1, v.GetProperty("denenmedi").GetInt32());
        Assert.Equal(2, o.GetProperty("raporSayisi").GetInt32());
        Assert.Equal("Tamamlandi", o.GetProperty("sonSorgu").GetProperty("durum").GetString());
        var hata = Assert.Single(o.GetProperty("hataDagilimi").EnumerateArray());
        Assert.Equal("105", hata.GetProperty("anahtar").GetString());
        Assert.StartsWith("105: ", hata.GetProperty("etiket").GetString(), StringComparison.Ordinal);
        Assert.Equal(2, o.GetProperty("vakaDagilimi").EnumerateArray().Sum(x => x.GetProperty("sayi").GetInt32()));

        var liste = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/panel/isyerleri"));
        Assert.Equal(3, liste.GetProperty("toplam").GetInt32());
        var metin = liste.GetRawText() + o.GetRawText();
        foreach (var gizli in new[] { SahteTc, SahteSgkSunucusu.DogruSifre, "Sahte-Yanlis-Sifre", SahteSgkSunucusu.RaporTc, SahteSgkSunucusu.RaporAdSoyad })
        {
            Assert.DoesNotContain(gizli, metin, StringComparison.Ordinal);
        }

        var raporlu = liste.GetProperty("kayitlar").EnumerateArray().Single(x => x.GetProperty("unvan").GetString() == "Raporlu");
        Assert.True(raporlu.GetProperty("kimlikTamam").GetBoolean());
        Assert.False(raporlu.GetProperty("sistemSifresiVar").GetBoolean());
        Assert.Equal("Basarili", raporlu.GetProperty("viziteSonuc").GetString());
        Assert.Equal(2, raporlu.GetProperty("raporSayisi").GetInt32());

        async Task<string[]> Filtre(string durum) =>
            [.. (await yonetici.GetFromJsonAsync<JsonElement>(U($"/api/v1/panel/isyerleri?durum={durum}"))).GetProperty("kayitlar").EnumerateArray().Select(x => x.GetProperty("unvan").GetString()!)];
        Assert.Equal(["Bilgisiz"], await Filtre("KimlikEksik"));
        Assert.Equal(["Hatalı Şifre"], await Filtre("Hatali"));
        Assert.Equal(["Raporlu"], await Filtre("Basarili"));
        Assert.Equal(["Bilgisiz"], await Filtre("Denenmedi"));
        Assert.Equal(["Raporlu"], [.. (await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/panel/isyerleri?ara=rapor"))).GetProperty("kayitlar").EnumerateArray().Select(x => x.GetProperty("unvan").GetString()!)]);

        // Başka kiracı hiçbir şey görmez.
        var (_, baska) = await KiraciVeYonetici(F);
        Assert.Equal(0, (await baska.GetFromJsonAsync<JsonElement>(U("/api/v1/panel/ozet"))).GetProperty("isyeriSayisi").GetInt32());
    }
}
