using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Doruk.Application.Isyerleri;
using Doruk.Application.Kasa;
using Doruk.Domain.Isyerleri;
using Doruk.Infrastructure.Kasa;
using Doruk.Infrastructure.Kimlik;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static Doruk.IntegrationTests.KimlikYardim;

namespace Doruk.IntegrationTests;

/// <summary>
/// SGK şifre kasası: şifreli saklama, yalnızca yazılabilen API, yetki, RLS, denetim kaydı, oturum/TOTP anahtarlarının
/// şifrelenmesi ve anahtar yenileme. Tüm TC numaraları ve şifreler sahtedir.
/// </summary>
[Collection(PostgresTestGrubu.Ad)]
public sealed class KasaTests(PostgresFixture pg) : IAsyncLifetime, IDisposable
{
    private const string SahteTc = "10000000146";
    private const string SistemSifresi = "Sahte-Sistem-Sifre-1";
    private const string IsyeriSifresi = "Sahte-Isyeri-Sifre-2";
    private readonly KimlikFactory _factory = new(pg, superTotpZorunlu: false);

    public Task InitializeAsync() => HazirlaAsync(_factory);

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Sifreler_sifreli_saklanir_ve_api_hic_dondurmez()
    {
        var (tenant, yonetici) = await KiraciVeYonetici(_factory);
        var w = await Isyeri(yonetici);

        var yaz = await yonetici.PutAsJsonAsync(U($"/api/v1/isyerleri/{w}/sgk-kimlik"),
            new { kullaniciAdi = SahteTc, sistemSifresi = SistemSifresi, isyeriSifresi = IsyeriSifresi });
        var govde = await yaz.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, yaz.StatusCode);
        Gizli(govde);

        var durum = await yonetici.GetFromJsonAsync<JsonElement>(U($"/api/v1/isyerleri/{w}/sgk-kimlik"));
        Gizli(durum.GetRawText());
        Assert.True(durum.GetProperty("kullaniciAdiTanimli").GetBoolean());
        Assert.Equal("*********46", durum.GetProperty("kullaniciAdiMaskeli").GetString());
        Assert.True(durum.GetProperty("sistemSifresiTanimli").GetBoolean());
        Assert.True(durum.GetProperty("isyeriSifresiTanimli").GetBoolean());
        Assert.False(durum.GetProperty("viziteSifresiTanimli").GetBoolean());

        // Veritabanında düz metin yok.
        await using var conn = await Admin();
        foreach (var gizli in new[] { SahteTc, SistemSifresi, IsyeriSifresi })
        {
            await using var cmd = new NpgsqlCommand("""
                SELECT count(*) FROM workplace_sgk_credentials
                WHERE position(convert_to(@g, 'UTF8') IN coalesce(username_enc, '') || coalesce(system_password_enc, '') || coalesce(workplace_password_enc, '')) > 0
                   OR position(@g IN coalesce(username_last_digits, '')) > 0
                """, conn);
            cmd.Parameters.AddWithValue("g", gizli);
            Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        // Uygulama içinde doğru çözülür.
        Assert.Equal(SistemSifresi, await Coz(tenant, w, SgkKimlikAlani.SistemSifresi));
        Assert.Equal(SahteTc, await Coz(tenant, w, SgkKimlikAlani.KullaniciAdi));

        // Boş bırakılan alan değişmez; silme yalnızca o alanı kaldırır.
        Assert.Equal(HttpStatusCode.OK, (await yonetici.PutAsJsonAsync(U($"/api/v1/isyerleri/{w}/sgk-kimlik"), new { viziteSifresi = "Sahte-Vizite-3" })).StatusCode);
        Assert.Equal(SistemSifresi, await Coz(tenant, w, SgkKimlikAlani.SistemSifresi));
        var sil = await (await yonetici.DeleteAsync(U($"/api/v1/isyerleri/{w}/sgk-kimlik/IsyeriSifresi"))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(sil.GetProperty("isyeriSifresiTanimli").GetBoolean());
        Assert.True(sil.GetProperty("sistemSifresiTanimli").GetBoolean());
    }

    [Fact]
    public async Task Baska_isyerine_kopyalanan_sifreli_deger_cozulemez()
    {
        var (tenant, yonetici) = await KiraciVeYonetici(_factory);
        var w1 = await Isyeri(yonetici);
        var w2 = await Isyeri(yonetici);
        await yonetici.PutAsJsonAsync(U($"/api/v1/isyerleri/{w1}/sgk-kimlik"), new { sistemSifresi = SistemSifresi });
        await yonetici.PutAsJsonAsync(U($"/api/v1/isyerleri/{w2}/sgk-kimlik"), new { sistemSifresi = "Sahte-Baska-Sifre-9" });

        await using (var conn = await Admin())
        await using (var cmd = new NpgsqlCommand("""
            UPDATE workplace_sgk_credentials SET system_password_enc = (SELECT system_password_enc FROM workplace_sgk_credentials WHERE workplace_id = @w1)
            WHERE workplace_id = @w2
            """, conn))
        {
            cmd.Parameters.AddWithValue("w1", w1);
            cmd.Parameters.AddWithValue("w2", w2);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }

        await Assert.ThrowsAsync<GizliVeriException>(() => Coz(tenant, w2, SgkKimlikAlani.SistemSifresi));
    }

    [Fact]
    public async Task Yazma_ONAY_ister_baska_kiraci_hic_goremez_ve_hatalar_degeri_icermez()
    {
        var (_, yonetici) = await KiraciVeYonetici(_factory);
        var (_, baska) = await KiraciVeYonetici(_factory);
        var w = await Isyeri(yonetici);
        var eposta = $"kasa-uzman-{Guid.NewGuid():N}@a.test";
        var uzman = await KullaniciOlustur(yonetici, eposta, Doruk.Infrastructure.Kimlik.Roller.Uzman);
        await yonetici.PutAsJsonAsync(U($"/api/v1/kullanicilar/{uzman}/isyeri-yetkileri"),
            new[] { new { isyeriId = w, sorgu = true, yazma = true, onay = false } });

        var c = _factory.Tarayici();
        await Giris(c, eposta, Parola);
        await ParolaDegistir(c, Parola, "Kasa-Uzman-Parola-1");

        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(U($"/api/v1/isyerleri/{w}/sgk-kimlik"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PutAsJsonAsync(U($"/api/v1/isyerleri/{w}/sgk-kimlik"), new { sistemSifresi = SistemSifresi })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.DeleteAsync(U($"/api/v1/isyerleri/{w}/sgk-kimlik/SistemSifresi"))).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await baska.GetAsync(U($"/api/v1/isyerleri/{w}/sgk-kimlik"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await baska.PutAsJsonAsync(U($"/api/v1/isyerleri/{w}/sgk-kimlik"), new { sistemSifresi = SistemSifresi })).StatusCode);

        const string hataliTc = "98765X";
        var uzun = new string('Ş', 129);
        foreach (var govde in new object[] { new { kullaniciAdi = hataliTc }, new { sistemSifresi = uzun }, new { } })
        {
            var r = await yonetici.PutAsJsonAsync(U($"/api/v1/isyerleri/{w}/sgk-kimlik"), govde);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            var metin = await r.Content.ReadAsStringAsync();
            Assert.DoesNotContain(hataliTc, metin, StringComparison.Ordinal);
            Assert.DoesNotContain(uzun, metin, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Her_degisiklik_denetim_kaydina_degersiz_yazilir_ve_kayit_silinemez()
    {
        var (tenant, yonetici) = await KiraciVeYonetici(_factory);
        var w = await Isyeri(yonetici);
        await yonetici.PutAsJsonAsync(U($"/api/v1/isyerleri/{w}/sgk-kimlik"), new { sistemSifresi = SistemSifresi, kullaniciAdi = SahteTc });
        await yonetici.DeleteAsync(U($"/api/v1/isyerleri/{w}/sgk-kimlik/SistemSifresi"));

        await using var conn = await Admin();
        await using (var cmd = new NpgsqlCommand("SELECT action, details::text FROM audit_log WHERE tenant_id = @t AND target_id = @w AND action LIKE 'sgk_kimlik.%' ORDER BY seq", conn))
        {
            cmd.Parameters.AddWithValue("t", tenant);
            cmd.Parameters.AddWithValue("w", w.ToString());
            await using var r = await cmd.ExecuteReaderAsync();
            var kayitlar = new List<(string, string)>();
            while (await r.ReadAsync())
            {
                kayitlar.Add((r.GetString(0), r.GetString(1)));
            }

            Assert.Equal(["sgk_kimlik.yaz", "sgk_kimlik.sil"], kayitlar.Select(k => k.Item1));
            Assert.Contains("SistemSifresi", kayitlar[0].Item2, StringComparison.Ordinal);
            Assert.All(kayitlar, k => Gizli(k.Item2));
        }

        // Tablo sahibi bile değiştiremez / silemez (tetikleyici).
        await using (var guncelle = new NpgsqlCommand("UPDATE audit_log SET action = 'x' WHERE tenant_id = @t", conn))
        {
            guncelle.Parameters.AddWithValue("t", tenant);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => guncelle.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
        }

        // Uygulama rolünün silme yetkisi yok.
        await using var app = new NpgsqlConnection(pg.AppConnectionString);
        await app.OpenAsync();
        await using (var ayar = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, false)", app))
        {
            ayar.Parameters.AddWithValue("t", tenant.ToString());
            await ayar.ExecuteNonQueryAsync();
        }

        await using var sil = new NpgsqlCommand("DELETE FROM audit_log", app);
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => sil.ExecuteNonQueryAsync())).SqlState);
    }

    [Fact]
    public async Task Baska_kiracinin_sifre_kaydi_ve_veri_anahtari_RLS_ile_gorunmez()
    {
        var (a, ay) = await KiraciVeYonetici(_factory);
        var (b, _) = await KiraciVeYonetici(_factory);
        var w = await Isyeri(ay);
        await ay.PutAsJsonAsync(U($"/api/v1/isyerleri/{w}/sgk-kimlik"), new { sistemSifresi = SistemSifresi });

        await using var app = new NpgsqlConnection(pg.AppConnectionString);
        await app.OpenAsync();
        await using (var ayar = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, false)", app))
        {
            ayar.Parameters.AddWithValue("t", b.ToString());
            await ayar.ExecuteNonQueryAsync();
        }

        await using var k = new NpgsqlCommand("SELECT (SELECT count(*) FROM workplace_sgk_credentials WHERE tenant_id = @a) + (SELECT count(*) FROM data_keys WHERE tenant_id = @a)", app);
        k.Parameters.AddWithValue("a", a);
        Assert.Equal(0L, (long)(await k.ExecuteScalarAsync())!);

        await using var guncelle = new NpgsqlCommand("UPDATE workplace_sgk_credentials SET system_password_enc = NULL WHERE workplace_id = @w", app);
        guncelle.Parameters.AddWithValue("w", w);
        Assert.Equal(0, await guncelle.ExecuteNonQueryAsync());
    }

    [Fact]
    public async Task Oturum_ve_TOTP_anahtarlari_veritabaninda_sifreli()
    {
        var (tenant, yonetici) = await KiraciVeYonetici(_factory, totpZorunlu: true);
        Assert.Equal(HttpStatusCode.OK, (await yonetici.GetAsync(U("/api/v1/auth/ben"))).StatusCode);

        await using var conn = await Admin();
        await using (var cmd = new NpgsqlCommand("SELECT t.value FROM user_tokens t JOIN users u ON u.id = t.user_id WHERE u.tenant_id = @t", conn))
        {
            cmd.Parameters.AddWithValue("t", tenant);
            await using var r = await cmd.ExecuteReaderAsync();
            var sayi = 0;
            while (await r.ReadAsync())
            {
                Assert.StartsWith("dk1:", r.GetString(0), StringComparison.Ordinal);
                sayi++;
            }

            Assert.True(sayi >= 2, "TOTP anahtarı ve kurtarma kodları bekleniyordu.");
        }

        await using var dp = new NpgsqlCommand("SELECT xml FROM data_protection_keys", conn);
        await using var x = await dp.ExecuteReaderAsync();
        var anahtar = 0;
        while (await x.ReadAsync())
        {
            Assert.Contains(KasaXmlSifreleyici.ElemanAdi, x.GetString(0), StringComparison.Ordinal);
            Assert.DoesNotContain("<value>", x.GetString(0), StringComparison.Ordinal);
            anahtar++;
        }

        Assert.True(anahtar > 0);
    }

    [Fact]
    public async Task Acilis_gecisi_P3ten_kalan_sifresiz_belirteci_sifreler()
    {
        var (_, yonetici) = await KiraciVeYonetici(_factory);
        var ben = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/auth/ben"));
        var kullanici = ben.GetProperty("kullaniciId").GetGuid();

        await using var conn = await Admin();
        await using (var ekle = new NpgsqlCommand("INSERT INTO user_tokens (user_id, login_provider, name, value) VALUES (@u, 'Eski', 'Deger', 'sifresiz-eski-deger')", conn))
        {
            ekle.Parameters.AddWithValue("u", kullanici);
            await ekle.ExecuteNonQueryAsync();
        }

        await KasaBaslatici.CalistirAsync(_factory.Services);

        await using var oku = new NpgsqlCommand("SELECT value FROM user_tokens WHERE user_id = @u AND login_provider = 'Eski'", conn);
        oku.Parameters.AddWithValue("u", kullanici);
        var deger = (string)(await oku.ExecuteScalarAsync())!;
        Assert.StartsWith("dk1:", deger, StringComparison.Ordinal);
        Assert.DoesNotContain("sifresiz-eski-deger", deger, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Anahtar_yenileme_yeni_surume_tasir_ve_eski_veriler_okunmaya_devam_eder()
    {
        var (tenant, yonetici) = await KiraciVeYonetici(_factory);
        var w = await Isyeri(yonetici);
        await yonetici.PutAsJsonAsync(U($"/api/v1/isyerleri/{w}/sgk-kimlik"), new { sistemSifresi = SistemSifresi });
        var onceki = await Surum(w);

        Assert.Equal(HttpStatusCode.Forbidden, (await yonetici.PostAsync(U("/api/v1/yonetim/kasa/anahtar-yenile"), null)).StatusCode);

        var super = _factory.Tarayici();
        await Giris(super, KimlikFactory.SuperEposta, SuperParola);
        var yanit = await super.PostAsync(U("/api/v1/yonetim/kasa/anahtar-yenile"), null);
        Assert.True(yanit.StatusCode == HttpStatusCode.OK, await yanit.Content.ReadAsStringAsync());

        Assert.True(await Surum(w) > onceki);
        Assert.Equal(SistemSifresi, await Coz(tenant, w, SgkKimlikAlani.SistemSifresi));
        // Oturumlar (sistem anahtarının eski sürümüyle şifreli oturum anahtarı) çalışmaya devam eder.
        Assert.Equal(HttpStatusCode.OK, (await yonetici.GetAsync(U("/api/v1/auth/ben"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Giris(_factory.Tarayici(), KimlikFactory.SuperEposta, SuperParola)).StatusCode);
    }

    // --- yardımcılar ---

    private async Task<int> Surum(Guid isyeri)
    {
        await using var conn = await Admin();
        await using var cmd = new NpgsqlCommand("SELECT system_password_enc FROM workplace_sgk_credentials WHERE workplace_id = @w", conn);
        cmd.Parameters.AddWithValue("w", isyeri);
        var b = (byte[])(await cmd.ExecuteScalarAsync())!;
        return System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(1, 4));
    }

    private async Task<string> Coz(Guid tenant, Guid isyeri, SgkKimlikAlani alan)
    {
        await using var kapsam = _factory.Services.CreateAsyncScope();
        using var _ = kapsam.ServiceProvider.GetRequiredService<OzelKapsam>().KiraciAdinaBaslat(tenant);
        var db = kapsam.ServiceProvider.GetRequiredService<Doruk.Infrastructure.Persistence.DorukDbContext>();
        var k = db.IsyeriSgkKimlikleri.Single(x => x.IsyeriId == isyeri);
        return await kapsam.ServiceProvider.GetRequiredService<IGizliVeriKoruyucu>()
            .CozAsync(tenant, SgkKimlikService.Baglam(isyeri, alan), k.Oku(alan)!, default);
    }

    private static async Task<Guid> Isyeri(HttpClient yonetici)
    {
        var sirket = await Olustur(yonetici, "/api/v1/sirketler", new { unvan = "Kasa Ltd", vergiNo = VergiNo() });
        return await Olustur(yonetici, "/api/v1/isyerleri", new { sirketId = sirket, sicilNo = Sicil(), unvan = "Kasa İşyeri" });
    }

    private async Task<NpgsqlConnection> Admin()
    {
        var c = new NpgsqlConnection(pg.AdminConnectionString);
        await c.OpenAsync();
        return c;
    }

    private static void Gizli(string metin)
    {
        foreach (var g in new[] { SahteTc, SistemSifresi, IsyeriSifresi })
        {
            Assert.DoesNotContain(g, metin, StringComparison.Ordinal);
        }
    }
}
