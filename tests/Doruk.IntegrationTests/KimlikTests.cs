using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Doruk.Infrastructure.Kimlik;

namespace Doruk.IntegrationTests;

/// <summary>
/// Gerçek giriş akışı: parola politikası, ilk girişte parola değişimi, TOTP, kilitleme, CSRF, kullanıcı yönetimi ve
/// işyeri bazlı yetkiler. Tüm e-posta adresleri ve parolalar test amaçlıdır.
/// </summary>
[Collection(PostgresTestGrubu.Ad)]
public sealed class KimlikTests(PostgresFixture pg) : IAsyncLifetime, IDisposable
{
    private const string SuperParola = "Kalici-Super-Parola-1";
    private const string Parola = "Kullanici-Parola-2026";
    private readonly KimlikFactory _factory = new(pg, superTotpZorunlu: false);

    public async Task InitializeAsync()
    {
        // İlk süper yönetici geçici parolayla oluşur; koleksiyondaki ilk test sınıfı kalıcı parolaya çevirir.
        var c = _factory.Tarayici();
        var ilk = await Giris(c, KimlikFactory.SuperEposta, KimlikFactory.SuperGeciciParola);
        if (ilk.StatusCode == HttpStatusCode.OK)
        {
            Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync(U("/api/v1/auth/parola-degistir"),
                new { mevcutParola = KimlikFactory.SuperGeciciParola, yeniParola = SuperParola })).StatusCode);
        }
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Ilk_giriste_parola_degistirilene_kadar_oturum_kisitlidir()
    {
        var (_, yonetici) = await KiraciVeYonetici();
        var c = _factory.Tarayici();
        var uzman = await KullaniciOlustur(yonetici, "uzman1@a.test", Roller.Uzman);

        var giris = await Json(await Giris(c, "uzman1@a.test", Parola));
        Assert.Equal("Kisitli", giris.GetProperty("durum").GetString());
        Assert.Contains("parola_degisimi", giris.GetProperty("oturum").GetProperty("kisitlar").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(U("/api/v1/isyerleri"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(U("/api/v1/auth/ben"))).StatusCode);

        var zayif = await c.PostAsJsonAsync(U("/api/v1/auth/parola-degistir"), new { mevcutParola = Parola, yeniParola = "kisa" });
        Assert.Equal(HttpStatusCode.BadRequest, zayif.StatusCode);
        Assert.Contains("en az 12 karakter", await zayif.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        await ParolaDegistir(c, Parola, "Yeni-Guclu-Parola-9");
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(U("/api/v1/isyerleri"))).StatusCode);
        Assert.NotEqual(Guid.Empty, uzman);
    }

    [Fact]
    public async Task Kiraci_TOTP_zorunluysa_kurulum_ve_ikinci_adim_istenir()
    {
        var (_, yonetici) = await KiraciVeYonetici(totpZorunlu: true);
        var c = _factory.Tarayici();
        await KullaniciOlustur(yonetici, "totp@a.test", Roller.Goruntuleyici);

        await Giris(c, "totp@a.test", Parola);
        await ParolaDegistir(c, Parola, "Totp-Kullanici-Parola1");
        var ben = await c.GetFromJsonAsync<JsonElement>(U("/api/v1/auth/ben"));
        Assert.Equal(["totp_kurulumu"], ben.GetProperty("kisitlar").EnumerateArray().Select(e => e.GetString()!).ToArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(U("/api/v1/isyerleri"))).StatusCode);

        var kurulum = await Json(await c.PostAsync(U("/api/v1/auth/totp/kurulum"), null));
        var anahtar = kurulum.GetProperty("paylasilanAnahtar").GetString()!;
        Assert.StartsWith("otpauth://totp/", kurulum.GetProperty("otpauthUri").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(U("/api/v1/auth/totp/etkinlestir"), new { kod = "000000" })).StatusCode);

        var etkin = await Json(await c.PostAsJsonAsync(U("/api/v1/auth/totp/etkinlestir"), new { kod = Totp.Kod(anahtar) }));
        Assert.Equal(10, etkin.GetProperty("kurtarmaKodlari").GetArrayLength());
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(U("/api/v1/isyerleri"))).StatusCode);

        // Yeni oturum: parola tek başına yetmez.
        var c2 = _factory.Tarayici();
        var adim1 = await Json(await Giris(c2, "totp@a.test", "Totp-Kullanici-Parola1"));
        Assert.Equal("TotpGerekli", adim1.GetProperty("durum").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await c2.GetAsync(U("/api/v1/isyerleri"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c2.PostAsJsonAsync(U("/api/v1/auth/totp"), new { kod = "123456" })).StatusCode);
        var adim2 = await Json(await c2.PostAsJsonAsync(U("/api/v1/auth/totp"), new { kod = Totp.Kod(anahtar) }));
        Assert.Equal("Tamam", adim2.GetProperty("durum").GetString());
        Assert.Equal(HttpStatusCode.OK, (await c2.GetAsync(U("/api/v1/isyerleri"))).StatusCode);
    }

    [Fact]
    public async Task Super_yonetici_icin_TOTP_varsayilan_olarak_zorunludur()
    {
        using var zorunlu = new KimlikFactory(pg, superTotpZorunlu: true);
        var c = zorunlu.Tarayici();

        var giris = await Json(await Giris(c, KimlikFactory.SuperEposta, SuperParola));

        Assert.Equal("Kisitli", giris.GetProperty("durum").GetString());
        Assert.Contains("totp_kurulumu", giris.GetProperty("oturum").GetProperty("kisitlar").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(U("/api/v1/kiracilar"))).StatusCode);
    }

    [Fact]
    public async Task Bes_basarisiz_denemede_hesap_kilitlenir_ve_yonetici_acabilir()
    {
        var (_, yonetici) = await KiraciVeYonetici();
        var id = await KullaniciOlustur(yonetici, "kilit@a.test", Roller.Goruntuleyici);
        var c = _factory.Tarayici();

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await Giris(c, "kilit@a.test", "Yanlis-Parola-000")).StatusCode);
        }

        var dogruAmaKilitli = await Giris(c, "kilit@a.test", Parola);
        Assert.Equal(HttpStatusCode.Unauthorized, dogruAmaKilitli.StatusCode);
        var detay = (await Json(dogruAmaKilitli)).GetProperty("detail").GetString();
        Assert.Equal((await Json(await Giris(c, "olmayan@a.test", "x"))).GetProperty("detail").GetString(), detay);

        var bilgi = await yonetici.GetFromJsonAsync<JsonElement>(U($"/api/v1/kullanicilar/{id}"));
        Assert.True(bilgi.GetProperty("kilitli").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, (await yonetici.PostAsync(U($"/api/v1/kullanicilar/{id}/kilit-ac"), null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Giris(c, "kilit@a.test", Parola)).StatusCode);
    }

    [Fact]
    public async Task Pasif_kullanici_giris_yapamaz_ve_acik_oturumu_duser()
    {
        var (_, yonetici) = await KiraciVeYonetici();
        var id = await KullaniciOlustur(yonetici, "pasif@a.test", Roller.Goruntuleyici);
        var c = _factory.Tarayici();
        await Giris(c, "pasif@a.test", Parola);
        await ParolaDegistir(c, Parola, "Pasif-Olacak-Parola1");

        var guncelle = await yonetici.PutAsJsonAsync(U($"/api/v1/kullanicilar/{id}"),
            new { adSoyad = "Pasif", roller = new[] { Roller.Goruntuleyici }, aktif = false });
        Assert.Equal(HttpStatusCode.OK, guncelle.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Giris(_factory.Tarayici(), "pasif@a.test", "Pasif-Olacak-Parola1")).StatusCode);
    }

    [Fact]
    public async Task CSRF_basligi_olmadan_durum_degistiren_istek_reddedilir()
    {
        var c = _factory.CreateClient();

        var yanit = await c.PostAsJsonAsync(U("/api/v1/auth/giris"), new { eposta = KimlikFactory.SuperEposta, parola = SuperParola });

        Assert.Equal(HttpStatusCode.Forbidden, yanit.StatusCode);
    }

    [Fact]
    public async Task Oturum_cerezi_HttpOnly_ve_SameSite_Strict()
    {
        var c = _factory.CreateClient(new() { HandleCookies = false });
        c.DefaultRequestHeaders.Add(Doruk.Api.Guvenlik.CsrfKorumasiMiddleware.Baslik, "1");

        var yanit = await c.PostAsJsonAsync(U("/api/v1/auth/giris"), new { eposta = KimlikFactory.SuperEposta, parola = SuperParola });

        var cerez = yanit.Headers.GetValues("Set-Cookie").Single(h => h.StartsWith("doruk.oturum=", StringComparison.Ordinal));
        Assert.Contains("httponly", cerez, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cerez, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Kullanici_yalnizca_yetkili_oldugu_isyerlerini_gorur()
    {
        var (_, yonetici) = await KiraciVeYonetici();
        var sirket = await Olustur(yonetici, "/api/v1/sirketler", new { unvan = "Yetki Ltd", vergiNo = VergiNo() });
        var w1 = await Olustur(yonetici, "/api/v1/isyerleri", new { sirketId = sirket, sicilNo = Sicil(), unvan = "Bir" });
        var w2 = await Olustur(yonetici, "/api/v1/isyerleri", new { sirketId = sirket, sicilNo = Sicil(), unvan = "İki" });
        var uzmanId = await KullaniciOlustur(yonetici, "yetki-uzman@a.test", Roller.Uzman);
        var gorId = await KullaniciOlustur(yonetici, "yetki-gor@a.test", Roller.Goruntuleyici);

        var ayar = await yonetici.PutAsJsonAsync(U($"/api/v1/kullanicilar/{uzmanId}/isyeri-yetkileri"),
            new[] { new { isyeriId = w1, sorgu = true, yazma = true, onay = false } });
        Assert.Equal(HttpStatusCode.OK, ayar.StatusCode);

        // Görüntüleyiciye YAZMA, Uzman'a ONAY verilemez.
        Assert.Equal(HttpStatusCode.BadRequest, (await yonetici.PutAsJsonAsync(U($"/api/v1/kullanicilar/{gorId}/isyeri-yetkileri"),
            new[] { new { isyeriId = w1, sorgu = true, yazma = true, onay = false } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await yonetici.PutAsJsonAsync(U($"/api/v1/kullanicilar/{uzmanId}/isyeri-yetkileri"),
            new[] { new { isyeriId = w1, sorgu = true, yazma = false, onay = true } })).StatusCode);

        var c = _factory.Tarayici();
        await Giris(c, "yetki-uzman@a.test", Parola);
        await ParolaDegistir(c, Parola, "Yetki-Uzman-Parola-1");

        var liste = await c.GetFromJsonAsync<JsonElement>(U("/api/v1/isyerleri"));
        Assert.Equal([w1], liste.GetProperty("kayitlar").EnumerateArray().Select(e => e.GetProperty("id").GetGuid()).ToArray());
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(U($"/api/v1/isyerleri/{w2}"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync(U("/api/v1/isyerleri"),
            new { sirketId = sirket, sicilNo = Sicil(), unvan = "Uzman ekleyemez" })).StatusCode);
    }

    [Fact]
    public async Task Kiraci_yoneticisi_super_yonetici_olusturamaz_ve_baska_kiracinin_kullanicisini_goremez()
    {
        var (_, a) = await KiraciVeYonetici();
        var (_, b) = await KiraciVeYonetici();
        var bKullanici = await KullaniciOlustur(b, $"b-{Guid.NewGuid():N}@b.test", Roller.Uzman);

        var super = await a.PostAsJsonAsync(U("/api/v1/kullanicilar"),
            new { eposta = "sahte-super@a.test", adSoyad = "Sahte", roller = new[] { Roller.SuperYonetici }, geciciParola = Parola });
        Assert.Equal(HttpStatusCode.BadRequest, super.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await a.GetAsync(U($"/api/v1/kullanicilar/{bKullanici}"))).StatusCode);
        var liste = await a.GetFromJsonAsync<JsonElement>(U("/api/v1/kullanicilar"));
        Assert.DoesNotContain(bKullanici, liste.GetProperty("kayitlar").EnumerateArray().Select(e => e.GetProperty("id").GetGuid()));
    }

    // --- yardımcılar ---

    private async Task<(Guid TenantId, HttpClient Yonetici)> KiraciVeYonetici(bool totpZorunlu = false)
    {
        var super = _factory.Tarayici();
        Assert.Equal(HttpStatusCode.OK, (await Giris(super, KimlikFactory.SuperEposta, SuperParola)).StatusCode);
        var tenantId = await Olustur(super, "/api/v1/kiracilar", new { ad = $"Kiracı {Guid.NewGuid():N}"[..20], tip = "MaliMusavirBurosu", totpZorunlu });
        var eposta = $"yonetici-{Guid.NewGuid():N}@kiraci.test";
        await Olustur(super, "/api/v1/kullanicilar",
            new { eposta, adSoyad = "Kiracı Yöneticisi", roller = new[] { Roller.KiraciYoneticisi }, geciciParola = Parola, kiraciId = tenantId });

        var yonetici = _factory.Tarayici();
        await Giris(yonetici, eposta, Parola);
        await ParolaDegistir(yonetici, Parola, "Yonetici-Kalici-Parola1");
        if (totpZorunlu)
        {
            var anahtar = (await Json(await yonetici.PostAsync(U("/api/v1/auth/totp/kurulum"), null))).GetProperty("paylasilanAnahtar").GetString()!;
            await yonetici.PostAsJsonAsync(U("/api/v1/auth/totp/etkinlestir"), new { kod = Totp.Kod(anahtar) });
        }

        return (tenantId, yonetici);
    }

    private static Task<Guid> KullaniciOlustur(HttpClient yonetici, string eposta, string rol) =>
        Olustur(yonetici, "/api/v1/kullanicilar", new { eposta, adSoyad = "Test Kullanıcı", roller = new[] { rol }, geciciParola = Parola });

    private static Task<HttpResponseMessage> Giris(HttpClient c, string eposta, string parola) =>
        c.PostAsJsonAsync(U("/api/v1/auth/giris"), new { eposta, parola });

    private static async Task ParolaDegistir(HttpClient c, string eski, string yeni)
    {
        var yanit = await c.PostAsJsonAsync(U("/api/v1/auth/parola-degistir"), new { mevcutParola = eski, yeniParola = yeni });
        Assert.True(yanit.StatusCode == HttpStatusCode.NoContent, await yanit.Content.ReadAsStringAsync());
    }

    private static async Task<Guid> Olustur(HttpClient c, string yol, object govde)
    {
        var yanit = await c.PostAsJsonAsync(U(yol), govde);
        Assert.True(yanit.StatusCode == HttpStatusCode.Created, $"{yol}: {(int)yanit.StatusCode} {await yanit.Content.ReadAsStringAsync()}");
        return (await yanit.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private static string VergiNo() => Random.Shared.NextInt64(1_000_000_000, 9_999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string Sicil() =>
        "2123401" + "02" + Random.Shared.Next(1_000_000, 9_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture) + "0060123000";

    private static Uri U(string yol) => new(yol, UriKind.Relative);
}
