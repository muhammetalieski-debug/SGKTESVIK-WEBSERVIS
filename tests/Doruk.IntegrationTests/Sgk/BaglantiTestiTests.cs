using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Doruk.Integration.Sgk;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static Doruk.IntegrationTests.KimlikYardim;

namespace Doruk.IntegrationTests.Sgk;

/// <summary>
/// P6a: SGK bağlantı testi altyapısı sahte SGK sunucusuyla. Gerçek SGK'ya istek gitmez; tüm TC numaraları ve
/// şifreler sahtedir.
/// </summary>
[Collection(PostgresTestGrubu.Ad)]
public sealed class BaglantiTestiTests(PostgresFixture pg) : IAsyncLifetime, IDisposable
{
    private const string SahteTc = "10000000146";
    private const string HataliSifre = "Sahte-Hatali-Sifre";
    private const string SahteIsyeriKodu = "4321";
    private readonly SahteSgkSunucusu _sunucu = new();
    private KimlikFactory? _factory;

    private KimlikFactory F => _factory ??= Fabrika(pg, _sunucu);

    public Task InitializeAsync() => HazirlaAsync(F);

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _factory?.Dispose();

    [Fact]
    public async Task Basarili_test_kaydedilir_sifre_hicbir_kayda_girmez_ve_dakikada_bir_sinirlanir()
    {
        var (_, yonetici) = await KiraciVeYonetici(F);
        var w = await Isyeri(yonetici);
        await KimlikYaz(yonetici, w, SahteSgkSunucusu.DogruSifre);
        var once = _sunucu.IstekSayisi;

        var r = await Test(yonetici, w);
        var metin = await r.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var j = JsonDocument.Parse(metin).RootElement;
        Assert.Equal("Basarili", j.GetProperty("sonuc").GetString());
        Assert.Equal(once + 1, _sunucu.IstekSayisi);
        Gizli(metin, SahteSgkSunucusu.DogruSifre);

        // Kasa kaydı, çağrı logu ve denetim kaydı.
        var durum = await yonetici.GetFromJsonAsync<JsonElement>(U($"/api/v1/isyerleri/{w}/sgk-kimlik"));
        Assert.Equal("Vizite: Basarili", durum.GetProperty("sonTestSonucu").GetString());
        await using var conn = await Admin();
        var log = await Satir(conn, $"SELECT request_masked || ' ' || response_masked || ' ' || operation || ' ' || success FROM sgk_call_logs WHERE workplace_id = '{w}'");
        Assert.Contains("giris", log, StringComparison.Ordinal);
        Assert.Contains("true", log, StringComparison.Ordinal);
        Gizli(log, SahteSgkSunucusu.DogruSifre);
        Assert.DoesNotContain(SahteSgkSunucusu.Belirtec, log, StringComparison.Ordinal);
        Assert.DoesNotContain(SahteIsyeriKodu, log, StringComparison.Ordinal);
        Assert.Equal(SahteIsyeriKodu, _sunucu.SonIsyeriKodu);
        var denetim = await Satir(conn, $"SELECT action || ' ' || result || ' ' || details::text FROM audit_log WHERE workplace_id = '{w}' AND action = 'sgk.baglanti_testi'");
        Assert.Contains("Basarili", denetim, StringComparison.Ordinal);
        Gizli(denetim, SahteSgkSunucusu.DogruSifre);

        // Dakikada bir test.
        Assert.Equal((HttpStatusCode)429, (await Test(yonetici, w)).StatusCode);
        Assert.Equal(once + 1, _sunucu.IstekSayisi);

        var liste = await yonetici.GetFromJsonAsync<JsonElement>(U($"/api/v1/isyerleri/{w}/baglanti-testi"));
        var vizite = liste.EnumerateArray().Single(x => x.GetProperty("servis").GetString() == "Vizite");
        Assert.Equal("Basarili", vizite.GetProperty("sonSonuc").GetString());
        Assert.True(vizite.GetProperty("etkin").GetBoolean());
        Assert.False(liste.EnumerateArray().Single(x => x.GetProperty("servis").GetString() == "IsverenSistemi").GetProperty("etkin").GetBoolean());
    }

    [Fact]
    public async Task Iki_hatali_sifreden_sonra_test_durur_bildirim_gider_ve_bilgi_degisince_acilir()
    {
        var (_, yonetici) = await KiraciVeYonetici(F);
        var w = await Isyeri(yonetici);
        await KimlikYaz(yonetici, w, HataliSifre);
        var once = _sunucu.IstekSayisi;

        var ilk = await Json(await Test(yonetici, w));
        Assert.Equal("HataliKimlik", ilk.GetProperty("sonuc").GetString());
        Assert.Equal("105", ilk.GetProperty("sgkHataKodu").GetString());
        Assert.StartsWith("Kullanıcı Adı, Kullanıcı Kodu veya Şifre hatalı", ilk.GetProperty("sgkHataAciklamasi").GetString(), StringComparison.Ordinal);
        Assert.False(ilk.GetProperty("testDurduruldu").GetBoolean());
        Assert.Equal(once + 1, _sunucu.IstekSayisi); // Hatalı şifre (sonuç kodu 105) yeniden denenmez.

        await ZamaniGeriAl(w);
        var ikinci = await Json(await Test(yonetici, w));
        Assert.Equal("HataliKimlik", ikinci.GetProperty("sonuc").GetString());
        Assert.True(ikinci.GetProperty("testDurduruldu").GetBoolean());
        Assert.Equal(once + 2, _sunucu.IstekSayisi);

        await ZamaniGeriAl(w);
        Assert.Equal(HttpStatusCode.Conflict, (await Test(yonetici, w)).StatusCode);
        Assert.Equal(once + 2, _sunucu.IstekSayisi);

        // Kiracı yöneticisine uygulama içi bildirim gider; şifre içermez.
        var bildirimler = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/bildirimler?okunmamis=true"));
        var bu = bildirimler.GetProperty("kayitlar").EnumerateArray().Where(b => b.GetProperty("isyeriId").GetString() == w.ToString()).ToList();
        Assert.Equal(2, bu.Count);
        Gizli(bildirimler.GetRawText(), HataliSifre);
        Assert.Equal(HttpStatusCode.NoContent, (await yonetici.PostAsync(U($"/api/v1/bildirimler/{bu[0].GetProperty("id").GetGuid()}/okundu"), null)).StatusCode);
        var kalan = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/bildirimler?okunmamis=true"));
        Assert.Single(kalan.GetProperty("kayitlar").EnumerateArray(), b => b.GetProperty("isyeriId").GetString() == w.ToString());

        // Bilgiler güncellenince kilit kalkar.
        await KimlikYaz(yonetici, w, SahteSgkSunucusu.DogruSifre);
        var son = await Json(await Test(yonetici, w));
        Assert.Equal("Basarili", son.GetProperty("sonuc").GetString());
    }

    [Fact]
    public async Task Eksik_bilgi_ve_etkin_olmayan_servis_SGKyi_cagirmaz_bilinmeyen_kod_sozluge_eklenir()
    {
        var (_, yonetici) = await KiraciVeYonetici(F);
        var w = await Isyeri(yonetici);
        var once = _sunucu.IstekSayisi;

        var eksik = await Json(await Test(yonetici, w));
        Assert.Equal("EksikKimlik", eksik.GetProperty("sonuc").GetString());
        Assert.Contains("işyeri şifresi", eksik.GetProperty("mesaj").GetString(), StringComparison.Ordinal);

        var etkinDegil = await Json(await Test(yonetici, w, "IsverenSistemi"));
        Assert.Equal("EtkinDegil", etkinDegil.GetProperty("sonuc").GetString());
        Assert.Equal(once, _sunucu.IstekSayisi);

        await KimlikYaz(yonetici, w, SahteSgkSunucusu.KodDonenSifre);
        var kod = await Json(await Test(yonetici, w));
        Assert.Equal("SgkHatasi", kod.GetProperty("sonuc").GetString());
        Assert.Equal("777", kod.GetProperty("sgkHataKodu").GetString());
        Assert.Equal(JsonValueKind.Null, kod.GetProperty("sgkHataAciklamasi").ValueKind); // Sözlükte kaynağı olan açıklama yok.
        await using var conn = await Admin();
        Assert.Equal("Vizite/777/", await Satir(conn, "SELECT service || '/' || code || '/' || coalesce(message, '') FROM sgk_error_codes WHERE code = '777'"));
    }

    [Fact]
    public async Task SORGU_yetkisi_yeterli_yetkisiz_ve_baska_kiraci_erisemez()
    {
        var (_, yonetici) = await KiraciVeYonetici(F);
        var (_, baska) = await KiraciVeYonetici(F);
        var w = await Isyeri(yonetici);
        await KimlikYaz(yonetici, w, SahteSgkSunucusu.DogruSifre);

        var eposta = $"bt-uzman-{Guid.NewGuid():N}@a.test";
        var uzman = await KullaniciOlustur(yonetici, eposta, Doruk.Infrastructure.Kimlik.Roller.Goruntuleyici);
        var c = F.Tarayici();
        await Giris(c, eposta, Parola);
        await ParolaDegistir(c, Parola, "Bt-Uzman-Parola-1");
        Assert.Equal(HttpStatusCode.NotFound, (await Test(c, w)).StatusCode);

        await yonetici.PutAsJsonAsync(U($"/api/v1/kullanicilar/{uzman}/isyeri-yetkileri"),
            new[] { new { isyeriId = w, sorgu = true, yazma = false, onay = false } });
        Assert.Equal(HttpStatusCode.OK, (await Test(c, w)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await Test(baska, w)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await baska.GetAsync(U($"/api/v1/isyerleri/{w}/baglanti-testi"))).StatusCode);

        // RLS: başka kiracının oturumu bağlantı durumu satırlarını göremez.
        await using var app = new NpgsqlConnection(pg.AppConnectionString);
        await app.OpenAsync();
        await using var cmd = new NpgsqlCommand($"SELECT set_config('app.tenant_id', '{Guid.NewGuid()}', false); SELECT count(*) FROM sgk_connection_status WHERE workplace_id = '{w}'", app);
        await using var rd = await cmd.ExecuteReaderAsync();
        await rd.NextResultAsync();
        await rd.ReadAsync();
        Assert.Equal(0L, rd.GetInt64(0));
    }

    [Fact]
    public async Task Gecici_SGK_hatasi_en_fazla_iki_kez_yeniden_denenir()
    {
        // Ayrı uygulama: devre kesici sayacı diğer testleri etkilemesin.
        var sunucu = new SahteSgkSunucusu();
        using var f = Fabrika(pg, sunucu);
        var (_, yonetici) = await KiraciVeYonetici(f);
        var w = await Isyeri(yonetici);
        await KimlikYaz(yonetici, w, SahteSgkSunucusu.GeciciHataSifresi);

        var r = await Json(await Test(yonetici, w));
        Assert.Equal("ErisimHatasi", r.GetProperty("sonuc").GetString());
        Assert.Equal(1 + SgkHttp.AzamiYenidenDeneme, sunucu.IstekSayisi);
    }

    private static KimlikFactory Fabrika(PostgresFixture pg, SahteSgkSunucusu sunucu) => new(
        pg,
        superTotpZorunlu: false,
        new Dictionary<string, string>
        {
            ["Sgk:Vizite:Etkin"] = "true",
            ["Sgk:Vizite:Adres"] = "http://sahte-sgk.test/",
        },
        s =>
        {
            s.AddHttpClient(SgkHttp.IstemciAdi(Doruk.Domain.Sgk.SgkServisi.Vizite)).ConfigurePrimaryHttpMessageHandler(sunucu.Isleyici);
        });

    private static Task<HttpResponseMessage> Test(HttpClient c, Guid w, string servis = "Vizite") =>
        c.PostAsJsonAsync(U($"/api/v1/isyerleri/{w}/baglanti-testi"), new { servis });

    private static async Task KimlikYaz(HttpClient c, Guid w, string sifre) =>
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync(U($"/api/v1/isyerleri/{w}/sgk-kimlik"), new { kullaniciAdi = SahteTc, ekKullaniciKodu = SahteIsyeriKodu, isyeriSifresi = sifre })).StatusCode);

    private static async Task<Guid> Isyeri(HttpClient yonetici)
    {
        var sirket = await Olustur(yonetici, "/api/v1/sirketler", new { unvan = "Bağlantı Ltd", vergiNo = VergiNo() });
        return await Olustur(yonetici, "/api/v1/isyerleri", new { sirketId = sirket, sicilNo = Sicil(), unvan = "Bağlantı İşyeri" });
    }

    private async Task ZamaniGeriAl(Guid w)
    {
        await using var conn = await Admin();
        await using var cmd = new NpgsqlCommand($"UPDATE sgk_connection_status SET last_attempt_at = last_attempt_at - interval '2 minutes' WHERE workplace_id = '{w}'", conn);
        Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
    }

    private async Task<NpgsqlConnection> Admin()
    {
        var c = new NpgsqlConnection(pg.AdminConnectionString);
        await c.OpenAsync();
        return c;
    }

    private static async Task<string> Satir(NpgsqlConnection conn, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        return (string)(await cmd.ExecuteScalarAsync())!;
    }

    private static void Gizli(string metin, string sifre)
    {
        Assert.DoesNotContain(sifre, metin, StringComparison.Ordinal);
        Assert.DoesNotContain(SahteTc, metin, StringComparison.Ordinal);
    }
}
