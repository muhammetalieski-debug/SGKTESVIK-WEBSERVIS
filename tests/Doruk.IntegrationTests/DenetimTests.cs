using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Doruk.Application.Denetim;
using Doruk.Infrastructure.Denetim;
using Doruk.Infrastructure.Kimlik;
using Doruk.Infrastructure.Loglama;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Serilog.Core;
using Serilog.Events;
using static Doruk.IntegrationTests.KimlikYardim;

namespace Doruk.IntegrationTests;

/// <summary>
/// P5: denetim kaydı kapsamı ve görünürlüğü, özet zinciri (eşzamanlılık, kurcalama), log maskeleme ve SGK çağrı
/// logu. Tüm TC numaraları, e-postalar ve şifreler sahtedir.
/// </summary>
[Collection(PostgresTestGrubu.Ad)]
public sealed class DenetimTests(PostgresFixture pg) : IAsyncLifetime, IDisposable
{
    private const string SahteTc = "10000000146";
    private readonly KimlikFactory _factory = new(pg, superTotpZorunlu: false);

    public Task InitializeAsync() => HazirlaAsync(_factory);

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Onemli_islemler_kim_ne_sonuc_ve_IP_ile_denetim_kaydina_yazilir()
    {
        var (tenant, yonetici) = await KiraciVeYonetici(_factory);
        var sirket = await Olustur(yonetici, "/api/v1/sirketler", new { unvan = "Denetim Ltd", vergiNo = VergiNo() });
        var w = await Olustur(yonetici, "/api/v1/isyerleri", new { sirketId = sirket, sicilNo = Sicil(), unvan = "Denetim İşyeri" });
        var eposta = $"uzman-{Guid.NewGuid():N}@kiraci.test";
        var uzman = await KullaniciOlustur(yonetici, eposta, Roller.Uzman);
        Assert.Equal(HttpStatusCode.OK, (await yonetici.PutAsJsonAsync(U($"/api/v1/kullanicilar/{uzman}/isyeri-yetkileri"),
            new[] { new { isyeriId = w, sorgu = true, yazma = true, onay = false } })).StatusCode);

        var c = _factory.Tarayici();
        const string YanlisParola = "Yanlis-Sahte-Parola-1";
        Assert.Equal(HttpStatusCode.Unauthorized, (await Giris(c, eposta, YanlisParola)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Giris(c, eposta, Parola)).StatusCode);
        await ParolaDegistir(c, Parola, "Uzman-Kalici-Parola-1");
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync(U("/api/v1/auth/cikis"), null)).StatusCode);

        var yanit = await yonetici.GetAsync(U("/api/v1/denetim?boyut=200"));
        var metin = await yanit.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        // Denetim kaydında e-posta ve parola yok.
        Assert.DoesNotContain(eposta, metin, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(YanlisParola, metin, StringComparison.Ordinal);
        Assert.DoesNotContain(Parola, metin, StringComparison.Ordinal);

        var kayitlar = (await Json(yanit)).GetProperty("kayitlar").EnumerateArray().ToList();
        Assert.All(kayitlar, k => Assert.Equal(tenant, k.GetProperty("kiraciId").GetGuid()));
        string[] Islemler(Guid? hedef = null) => [.. kayitlar
            .Where(k => hedef is null || k.GetProperty("hedefId").GetString() == hedef.ToString())
            .Select(k => $"{k.GetProperty("islem").GetString()}:{k.GetProperty("sonuc").GetString()}")];

        var tumu = Islemler();
        Assert.Contains("sirket.olustur:Basarili", tumu);
        Assert.Contains("isyeri.olustur:Basarili", tumu);
        Assert.Contains("kullanici.olustur:Basarili", tumu);
        Assert.Equal(
            ["kullanici.olustur:Basarili", "kullanici.isyeri_yetkileri:Basarili", "oturum.giris:Basarisiz", "oturum.giris:Basarili", "oturum.parola_degistir:Basarili", "oturum.cikis:Basarili"],
            Islemler(uzman).Reverse());

        var basarisiz = kayitlar.Single(k => k.GetProperty("islem").GetString() == "oturum.giris" && k.GetProperty("sonuc").GetString() == "Basarisiz" && k.GetProperty("hedefId").GetString() == uzman.ToString());
        Assert.Equal("parola", basarisiz.GetProperty("ayrinti").GetProperty("neden").GetString());
        Assert.False(string.IsNullOrEmpty(basarisiz.GetProperty("korelasyonId").GetString()));
        var isyeri = kayitlar.Single(k => k.GetProperty("islem").GetString() == "isyeri.olustur");
        Assert.Equal(w, isyeri.GetProperty("isyeriId").GetGuid());

        // Süzgeçler: önek ve sonuç.
        var oturum = await Json(await yonetici.GetAsync(U($"/api/v1/denetim?islem=oturum.&sonuc=Basarisiz&kullaniciId={uzman}")));
        Assert.Equal(1, oturum.GetProperty("toplam").GetInt32());
    }

    [Fact]
    public async Task Istemci_IP_adresi_kaydedilir()
    {
        // Test sunucusunda bağlantı adresi yoktur; gerçek sunucudaki gibi bir adres atanır (belgeleme aralığı).
        using var f = _factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IStartupFilter, SabitIpFiltresi>()));
        var korelasyon = Guid.NewGuid().ToString("N");
        var c = f.CreateClient();
        c.DefaultRequestHeaders.Add(Api.Guvenlik.CsrfKorumasiMiddleware.Baslik, "1");
        c.DefaultRequestHeaders.Add("X-Correlation-Id", korelasyon);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Giris(c, "yok@ornek.test", "Sahte-Parola-Ip-1")).StatusCode);

        await using var conn = await Admin();
        await using var cmd = new NpgsqlCommand("SELECT action, result, ip_address, tenant_id IS NULL, user_id IS NULL FROM audit_log WHERE correlation_id = @k", conn);
        cmd.Parameters.AddWithValue("k", korelasyon);
        await using var r = await cmd.ExecuteReaderAsync();
        Assert.True(await r.ReadAsync());
        Assert.Equal("oturum.giris", r.GetString(0));
        Assert.Equal("Basarisiz", r.GetString(1));
        Assert.Equal("203.0.113.7", r.GetString(2));
        Assert.True(r.GetBoolean(3));
        Assert.True(r.GetBoolean(4));
    }

    [Fact]
    public async Task Kiraci_yoneticisi_yalnizca_kendi_firmasini_gorur_digerleri_403_ve_red_kaydedilir()
    {
        var (tenantA, yoneticiA) = await KiraciVeYonetici(_factory);
        var (tenantB, yoneticiB) = await KiraciVeYonetici(_factory);
        await Olustur(yoneticiB, "/api/v1/sirketler", new { unvan = "B Ltd", vergiNo = VergiNo() });

        // B'nin kimliği süzgeçte verilse bile A yalnızca kendi kayıtlarını görür.
        var liste = await Json(await yoneticiA.GetAsync(U($"/api/v1/denetim?kiraciId={tenantB}&boyut=200")));
        var kayitlar = liste.GetProperty("kayitlar").EnumerateArray().ToList();
        Assert.NotEmpty(kayitlar);
        Assert.All(kayitlar, k => Assert.Equal(tenantA, k.GetProperty("kiraciId").GetGuid()));

        // Uzman ve Görüntüleyici denetim kaydını göremez; ret kaydedilir.
        foreach (var rol in new[] { Roller.Uzman, Roller.Goruntuleyici })
        {
            var eposta = $"{rol.ToLowerInvariant()}-{Guid.NewGuid():N}@kiraci.test";
            var id = await KullaniciOlustur(yoneticiA, eposta, rol);
            var c = _factory.Tarayici();
            await Giris(c, eposta, Parola);
            await ParolaDegistir(c, Parola, "Rol-Kalici-Parola-1");
            Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(U("/api/v1/denetim"))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsync(U("/api/v1/yonetim/denetim/dogrula"), null)).StatusCode);

            var red = await Json(await yoneticiA.GetAsync(U($"/api/v1/denetim?islem=erisim.reddedildi&kullaniciId={id}")));
            var hedefler = red.GetProperty("kayitlar").EnumerateArray().Select(k => k.GetProperty("hedefId").GetString()).ToList();
            Assert.Contains("GET /api/v1/denetim", hedefler);
            Assert.Contains("POST /api/v1/yonetim/denetim/dogrula", hedefler);
            Assert.All(red.GetProperty("kayitlar").EnumerateArray(), k => Assert.Equal("Reddedildi", k.GetProperty("sonuc").GetString()));
        }

        // RLS: uygulama rolü A bağlamında B'nin kayıtlarını ve zincir başını göremez.
        await using var app = await AppBaglanti(tenantA);
        await using var say = new NpgsqlCommand("SELECT (SELECT count(*) FROM audit_log WHERE tenant_id = @b) + (SELECT count(*) FROM audit_chain_heads WHERE tenant_id = @b)", app);
        say.Parameters.AddWithValue("b", tenantB);
        Assert.Equal(0L, (long)(await say.ExecuteScalarAsync())!);
    }

    [Fact]
    public async Task Eszamanli_eklemelerde_zincir_kesintisiz_ve_saglam_kalir()
    {
        var (tenant, _) = await KiraciVeYonetici(_factory);
        await Task.WhenAll(Enumerable.Range(0, 25).Select(async i =>
        {
            await using var app = await AppBaglanti(tenant);
            await using var ekle = new NpgsqlCommand(
                "INSERT INTO audit_log (id, tenant_id, action, target_type, occurred_at, result) VALUES (gen_random_uuid(), @t, 'test.eszamanli', 'test', now(), 'Basarili')", app);
            ekle.Parameters.AddWithValue("t", tenant);
            await ekle.ExecuteNonQueryAsync();
        }));

        await using var conn = await Admin();
        await using var cmd = new NpgsqlCommand("SELECT array_agg(seq ORDER BY seq) FROM audit_log WHERE tenant_id = @t", conn);
        cmd.Parameters.AddWithValue("t", tenant);
        var siralar = (long[])(await cmd.ExecuteScalarAsync())!;
        Assert.Equal(Enumerable.Range(1, siralar.Length).Select(x => (long)x), siralar);

        var z = await Zincir(tenant);
        Assert.True(z.Saglam, z.Sorun);
        Assert.Equal(siralar.Length, z.KayitSayisi);
    }

    [Fact]
    public async Task Uygulama_rolu_sira_ve_ozeti_belirleyemez_zincir_basina_yazamaz()
    {
        var (tenant, _) = await KiraciVeYonetici(_factory);
        await using var app = await AppBaglanti(tenant);
        await using (var ekle = new NpgsqlCommand("""
            INSERT INTO audit_log (id, tenant_id, action, target_type, occurred_at, result, seq, prev_hash, hash)
            VALUES (gen_random_uuid(), @t, 'test.sahte', 'test', now(), 'Basarili', 999999, '\x00', '\x00')
            RETURNING seq, length(hash)
            """, app))
        {
            ekle.Parameters.AddWithValue("t", tenant);
            await using var r = await ekle.ExecuteReaderAsync();
            Assert.True(await r.ReadAsync());
            Assert.NotEqual(999999L, r.GetInt64(0));
            Assert.Equal(32, r.GetInt32(1));
        }

        await using var bas = new NpgsqlCommand("UPDATE audit_chain_heads SET seq = 1", app);
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => bas.ExecuteNonQueryAsync())).SqlState);
        Assert.True((await Zincir(tenant)).Saglam);
    }

    [Fact]
    public async Task Kurcalanan_veya_sondan_silinen_kayit_dogrulamada_bulunur()
    {
        var (degisen, yoneticiD) = await KiraciVeYonetici(_factory);
        var (silinen, yoneticiS) = await KiraciVeYonetici(_factory);
        for (var i = 0; i < 2; i++)
        {
            await Olustur(yoneticiD, "/api/v1/sirketler", new { unvan = $"D{i} Ltd", vergiNo = VergiNo() });
            await Olustur(yoneticiS, "/api/v1/sirketler", new { unvan = $"S{i} Ltd", vergiNo = VergiNo() });
        }

        Assert.True((await Zincir(degisen)).Saglam);
        Assert.True((await Zincir(silinen)).Saglam);

        // Tablo sahibi koruma tetikleyicisini kapatıp bir kaydı değiştirir, diğer firmada son kaydı siler.
        await using (var conn = await Admin())
        {
            await using var kurcala = new NpgsqlCommand("""
                ALTER TABLE audit_log DISABLE TRIGGER audit_log_koruma;
                UPDATE audit_log SET details = '{"degisti":true}' WHERE tenant_id = @d AND seq = 2;
                DELETE FROM audit_log WHERE tenant_id = @s AND seq = (SELECT max(seq) FROM audit_log WHERE tenant_id = @s);
                ALTER TABLE audit_log ENABLE TRIGGER audit_log_koruma;
                """, conn);
            kurcala.Parameters.AddWithValue("d", degisen);
            kurcala.Parameters.AddWithValue("s", silinen);
            await kurcala.ExecuteNonQueryAsync();
        }

        var d = await Zincir(degisen);
        Assert.False(d.Saglam);
        Assert.Equal(2L, d.IlkBozukSira);
        Assert.Equal("ozet_uyusmuyor", d.Sorun);

        var s = await Zincir(silinen);
        Assert.False(s.Saglam);
        Assert.Equal("son_kayit_eksik", s.Sorun);
        Assert.Equal(s.KayitSayisi + 1, s.IlkBozukSira);

        // Doğrulama API'si de bozukluğu bildirir ve doğrulamanın kendisi denetim kaydına yazılır.
        var super = _factory.Tarayici();
        await Giris(super, KimlikFactory.SuperEposta, SuperParola);
        var sonuc = await Json(await super.PostAsync(U("/api/v1/yonetim/denetim/dogrula"), null));
        Assert.False(sonuc.GetProperty("saglam").GetBoolean());
        var zincirD = sonuc.GetProperty("zincirler").EnumerateArray().Single(z => z.TryGetProperty("kiraciId", out var k) && k.ValueKind == JsonValueKind.String && k.GetGuid() == degisen);
        Assert.Equal(2, zincirD.GetProperty("ilkBozukSira").GetInt64());
        var kayit = await Json(await super.GetAsync(U("/api/v1/denetim?islem=denetim.zincir_dogrula&sonuc=Basarisiz")));
        Assert.True(kayit.GetProperty("toplam").GetInt32() >= 1);
    }

    [Fact]
    public async Task Teknik_loglarda_sifre_TC_ve_eposta_gorunmez()
    {
        using var sink = new YakalayiciSink();
        using var f = _factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<ILogEventSink>(sink)));
        var (_, yonetici) = await KiraciVeYoneticiAsync(f);
        var sirket = await Olustur(yonetici, "/api/v1/sirketler", new { unvan = "Log Ltd", vergiNo = VergiNo() });
        var w = await Olustur(yonetici, "/api/v1/isyerleri", new { sirketId = sirket, sicilNo = Sicil(), unvan = "Log İşyeri" });
        Assert.Equal(HttpStatusCode.OK, (await yonetici.PutAsJsonAsync(U($"/api/v1/isyerleri/{w}/sgk-kimlik"),
            new { kullaniciAdi = SahteTc, sistemSifresi = "Sahte-Log-Sistem-1", isyeriSifresi = "Sahte-Log-Isyeri-2" })).StatusCode);

        var c = f.CreateClient();
        c.DefaultRequestHeaders.Add(Api.Guvenlik.CsrfKorumasiMiddleware.Baslik, "1");
        await Giris(c, "bilinmeyen-kisi@ornek.test", "Sahte-Log-Parola-3");

        // Geliştiricinin yanlışlıkla hassas veri loglaması da maskelenir (mesaj, özellik ve istisna).
        var logger = f.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Doruk.Test");
#pragma warning disable CA1848, CA2254 // Test: maskeleme bilerek kötü kullanımla denenir.
        logger.LogError(
            new InvalidOperationException("Bağlantı: Host=db;Password=Sahte-Log-Parola-4"),
            "TC {TcKimlikNo} ile {Aciklama}, parola {Parola}",
            SahteTc,
            $"kişi {SahteTc} sorgulandı",
            "Sahte-Log-Parola-5");
#pragma warning restore CA1848, CA2254

        var loglar = sink.Metin;
        Assert.Contains("Başarısız giriş denemesi", loglar, StringComparison.Ordinal);
        foreach (var gizli in new[] { SahteTc, "Sahte-Log-Sistem-1", "Sahte-Log-Isyeri-2", "Sahte-Log-Parola-3", "bilinmeyen-kisi@ornek.test", "Sahte-Log-Parola-4", "Sahte-Log-Parola-5", Parola })
        {
            Assert.DoesNotContain(gizli, loglar, StringComparison.Ordinal);
        }

        Assert.Contains("[TC]", loglar, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SGK_cagri_logu_maskelenir_firmaya_ozeldir_ve_saklama_suresi_dolunca_silinir()
    {
        var (tenant, _) = await KiraciVeYonetici(_factory);
        var (digerFirma, _) = await KiraciVeYonetici(_factory);
        const string Istek = $"<soap:Body><kullaniciAdi>{SahteTc}</kullaniciAdi><isyeriSifresi>Sahte-Cagri-1</isyeriSifresi><tcKimlikNo>{SahteTc}</tcKimlikNo></soap:Body>";
        var simdi = DateTimeOffset.UtcNow;

        await using (var kapsam = _factory.Services.CreateAsyncScope())
        {
            using var _ = kapsam.ServiceProvider.GetRequiredService<OzelKapsam>().KiraciAdinaBaslat(tenant);
            var gunluk = kapsam.ServiceProvider.GetRequiredService<ISgkCagriGunlugu>();
            await gunluk.YazAsync(new SgkCagrisi(null, "Test", "eski", simdi.AddDays(-91), TimeSpan.FromMilliseconds(120), 200, null, true, Istek, "<ok/>"), default);
            await gunluk.YazAsync(new SgkCagrisi(null, "Test", "yeni", simdi.AddDays(-1), TimeSpan.FromMilliseconds(80), 500, "HATA-1", false, Istek, $"hata: tc {SahteTc}"), default);
        }

        await using (var conn = await Admin())
        {
            await using var cmd = new NpgsqlCommand("SELECT operation, request_masked || response_masked FROM sgk_call_logs WHERE tenant_id = @t", conn);
            cmd.Parameters.AddWithValue("t", tenant);
            await using var r = await cmd.ExecuteReaderAsync();
            var n = 0;
            while (await r.ReadAsync())
            {
                n++;
                var govde = r.GetString(1);
                Assert.DoesNotContain(SahteTc, govde, StringComparison.Ordinal);
                Assert.DoesNotContain("Sahte-Cagri-1", govde, StringComparison.Ordinal);
                Assert.Contains("<isyeriSifresi>***</isyeriSifresi>", govde, StringComparison.Ordinal);
            }

            Assert.Equal(2, n);
        }

        // Başka firma göremez.
        await using (var app = await AppBaglanti(digerFirma))
        await using (var say = new NpgsqlCommand("SELECT count(*) FROM sgk_call_logs WHERE tenant_id = @t", app))
        {
            say.Parameters.AddWithValue("t", tenant);
            Assert.Equal(0L, (long)(await say.ExecuteScalarAsync())!);
        }

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Loglama:SgkCagriSaklamaGun"] = "90" }).Build();
        var bakim = new GunlukBakim(_factory.Services.GetRequiredService<IServiceScopeFactory>(), config, TimeProvider.System, NullLogger<GunlukBakim>.Instance);
        var sonuc = await bakim.CalistirAsync(default);
        Assert.True(sonuc.Calisti);
        Assert.True(sonuc.SilinenSgkCagrisi >= 1);
        Assert.NotNull(sonuc.Zincir);

        await using (var conn = await Admin())
        await using (var kalan = new NpgsqlCommand("SELECT array_agg(operation) FROM sgk_call_logs WHERE tenant_id = @t", conn))
        {
            kalan.Parameters.AddWithValue("t", tenant);
            Assert.Equal(["yeni"], (string[])(await kalan.ExecuteScalarAsync())!);
        }
    }

    private static async Task<(Guid, HttpClient)> KiraciVeYoneticiAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> f)
    {
        HttpClient Tarayici()
        {
            var c = f.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { HandleCookies = true, AllowAutoRedirect = false });
            c.DefaultRequestHeaders.Add(Api.Guvenlik.CsrfKorumasiMiddleware.Baslik, "1");
            return c;
        }

        var super = Tarayici();
        Assert.Equal(HttpStatusCode.OK, (await Giris(super, KimlikFactory.SuperEposta, SuperParola)).StatusCode);
        var tenantId = await Olustur(super, "/api/v1/kiracilar", new { ad = $"Log {Guid.NewGuid():N}"[..20], tip = "MaliMusavirBurosu" });
        var eposta = $"log-{Guid.NewGuid():N}@kiraci.test";
        await Olustur(super, "/api/v1/kullanicilar", new { eposta, adSoyad = "Log Yönetici", roller = new[] { Roller.KiraciYoneticisi }, geciciParola = Parola, kiraciId = tenantId });
        var y = Tarayici();
        await Giris(y, eposta, Parola);
        await ParolaDegistir(y, Parola, "Log-Kalici-Parola-1");
        return (tenantId, y);
    }

    private async Task<ZincirDurumu> Zincir(Guid tenant)
    {
        await using var app = await AppBaglanti(tenant);
        await using var cmd = new NpgsqlCommand("SELECT kayit_sayisi, ilk_bozuk_sira, sorun FROM audit_log_dogrula() WHERE tenant_id = @t", app);
        cmd.Parameters.AddWithValue("t", tenant);
        await using var r = await cmd.ExecuteReaderAsync();
        Assert.True(await r.ReadAsync());
        return new ZincirDurumu(tenant, r.GetInt64(0), r.IsDBNull(1) ? null : r.GetInt64(1), r.IsDBNull(2) ? null : r.GetString(2), null);
    }

    private async Task<NpgsqlConnection> AppBaglanti(Guid tenant)
    {
        var c = new NpgsqlConnection(pg.AppConnectionString);
        await c.OpenAsync();
        await using var ayar = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, false), set_config('app.super_admin', 'off', false)", c);
        ayar.Parameters.AddWithValue("t", tenant.ToString());
        await ayar.ExecuteNonQueryAsync();
        return c;
    }

    private async Task<NpgsqlConnection> Admin()
    {
        var c = new NpgsqlConnection(pg.AdminConnectionString);
        await c.OpenAsync();
        return c;
    }

    private sealed class SabitIpFiltresi : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((ctx, sonraki) =>
            {
                ctx.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.7");
                return sonraki(ctx);
            });
            next(app);
        };
    }

    /// <summary>Uygulamadaki maskeli biçimleyiciyle yazan yakalayıcı (konsol çıktısının aynısı).</summary>
    private sealed class YakalayiciSink : ILogEventSink, IDisposable
    {
        private readonly MaskeliJsonFormatter bicim = new();
        private readonly StringWriter yazici = new();
        private readonly Lock kilit = new();

        public string Metin
        {
            get
            {
                lock (kilit)
                {
                    return yazici.ToString();
                }
            }
        }

        public void Emit(LogEvent logEvent)
        {
            lock (kilit)
            {
                bicim.Format(logEvent, yazici);
            }
        }

        public void Dispose() => yazici.Dispose();
    }
}
