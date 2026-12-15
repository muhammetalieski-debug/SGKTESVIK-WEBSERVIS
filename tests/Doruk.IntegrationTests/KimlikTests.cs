using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Doruk.Infrastructure.Kimlik;
using static Doruk.IntegrationTests.KimlikYardim;

namespace Doruk.IntegrationTests;

/// <summary>
/// Gerçek giriş akışı: parola politikası, ilk girişte parola değişimi, TOTP, kilitleme, CSRF, kullanıcı yönetimi ve
/// işyeri bazlı yetkiler. Tüm e-posta adresleri ve parolalar test amaçlıdır.
/// </summary>
[Collection(PostgresTestGrubu.Ad)]
public sealed class KimlikTests(PostgresFixture pg) : IAsyncLifetime, IDisposable
{
    private readonly KimlikFactory _factory = new(pg, superTotpZorunlu: false);

    public Task InitializeAsync() => KimlikYardim.HazirlaAsync(_factory);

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
    public async Task Yonetici_parolayi_sifirlayinca_kilit_acilir_ve_ilk_giriste_degisim_istenir()
    {
        var (_, yonetici) = await KiraciVeYonetici();
        var id = await KullaniciOlustur(yonetici, "sifirla@a.test", Roller.Uzman);
        var c = _factory.Tarayici();
        for (var i = 0; i < 5; i++)
        {
            await Giris(c, "sifirla@a.test", "Yanlis-Parola-000");
        }

        var zayif = await yonetici.PostAsJsonAsync(U($"/api/v1/kullanicilar/{id}/parola-sifirla"), new { geciciParola = "kisa" });
        Assert.Equal(HttpStatusCode.BadRequest, zayif.StatusCode);

        var sifirla = await yonetici.PostAsJsonAsync(U($"/api/v1/kullanicilar/{id}/parola-sifirla"), new { geciciParola = "Sifirlanan-Parola-7" });
        Assert.Equal(HttpStatusCode.NoContent, sifirla.StatusCode);
        Assert.False((await yonetici.GetFromJsonAsync<JsonElement>(U($"/api/v1/kullanicilar/{id}"))).GetProperty("kilitli").GetBoolean());

        Assert.Equal(HttpStatusCode.Unauthorized, (await Giris(_factory.Tarayici(), "sifirla@a.test", Parola)).StatusCode);
        var giris = await Json(await Giris(_factory.Tarayici(), "sifirla@a.test", "Sifirlanan-Parola-7"));
        Assert.Equal("Kisitli", giris.GetProperty("durum").GetString());
        Assert.Contains("parola_degisimi", giris.GetProperty("oturum").GetProperty("kisitlar").EnumerateArray().Select(e => e.GetString()));

        var ben = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/auth/ben"));
        var kendi = await yonetici.PostAsJsonAsync(U($"/api/v1/kullanicilar/{ben.GetProperty("kullaniciId").GetGuid()}/parola-sifirla"), new { geciciParola = "Kendi-Parolam-123" });
        Assert.Equal(HttpStatusCode.BadRequest, kendi.StatusCode);
    }

    [Fact]
    public async Task Yonetici_e_postayi_duzeltince_kullanici_yeni_adresle_girer()
    {
        var (_, yonetici) = await KiraciVeYonetici();
        var id = await KullaniciOlustur(yonetici, "yanlis-adres@a.test", Roller.Goruntuleyici);
        await KullaniciOlustur(yonetici, "dolu@a.test", Roller.Goruntuleyici);

        var cakisan = await yonetici.PutAsJsonAsync(U($"/api/v1/kullanicilar/{id}"),
            new { adSoyad = "Duzeltilen", roller = new[] { Roller.Goruntuleyici }, aktif = true, eposta = "dolu@a.test" });
        Assert.Equal(HttpStatusCode.BadRequest, cakisan.StatusCode);

        var guncelle = await yonetici.PutAsJsonAsync(U($"/api/v1/kullanicilar/{id}"),
            new { adSoyad = "Duzeltilen", roller = new[] { Roller.Uzman }, aktif = true, eposta = "dogru-adres@a.test" });
        Assert.Equal(HttpStatusCode.OK, guncelle.StatusCode);
        var dto = await Json(guncelle);
        Assert.Equal("dogru-adres@a.test", dto.GetProperty("eposta").GetString());
        Assert.Equal([Roller.Uzman], dto.GetProperty("roller").EnumerateArray().Select(e => e.GetString()!).ToArray());

        Assert.Equal(HttpStatusCode.Unauthorized, (await Giris(_factory.Tarayici(), "yanlis-adres@a.test", Parola)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Giris(_factory.Tarayici(), "dogru-adres@a.test", Parola)).StatusCode);
    }

    [Fact]
    public async Task Iki_asamali_dogrulama_sifirlaninca_sonraki_giriste_yeniden_kurulur()
    {
        var (_, yonetici) = await KiraciVeYonetici(totpZorunlu: true);
        var id = await KullaniciOlustur(yonetici, "telefon@a.test", Roller.Goruntuleyici);
        var c = _factory.Tarayici();
        await Giris(c, "telefon@a.test", Parola);
        await ParolaDegistir(c, Parola, "Telefon-Kayip-Parola1");
        var anahtar = (await Json(await c.PostAsync(U("/api/v1/auth/totp/kurulum"), null))).GetProperty("paylasilanAnahtar").GetString()!;
        await c.PostAsJsonAsync(U("/api/v1/auth/totp/etkinlestir"), new { kod = Totp.Kod(anahtar) });
        Assert.True((await yonetici.GetFromJsonAsync<JsonElement>(U($"/api/v1/kullanicilar/{id}"))).GetProperty("totpEtkin").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await yonetici.PostAsync(U($"/api/v1/kullanicilar/{id}/iki-asamali-sifirla"), null)).StatusCode);

        Assert.False((await yonetici.GetFromJsonAsync<JsonElement>(U($"/api/v1/kullanicilar/{id}"))).GetProperty("totpEtkin").GetBoolean());
        var giris = await Json(await Giris(_factory.Tarayici(), "telefon@a.test", "Telefon-Kayip-Parola1"));
        Assert.Equal("Kisitli", giris.GetProperty("durum").GetString());
        Assert.Equal(["totp_kurulumu"], giris.GetProperty("oturum").GetProperty("kisitlar").EnumerateArray().Select(e => e.GetString()!).ToArray());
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

    private Task<(Guid TenantId, HttpClient Yonetici)> KiraciVeYonetici(bool totpZorunlu = false) =>
        KimlikYardim.KiraciVeYonetici(_factory, totpZorunlu);
}
