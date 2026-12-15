using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Doruk.Infrastructure.Vizite;
using Doruk.Integration.Sgk;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static Doruk.IntegrationTests.KimlikYardim;

namespace Doruk.IntegrationTests.Sgk;

/// <summary>Toplu Vizite rapor sorgusu (yalnızca okuma) sahte SGK sunucusuyla. Tüm TC ve şifreler sahtedir.</summary>
[Collection(PostgresTestGrubu.Ad)]
public sealed class ViziteSorguTests(PostgresFixture pg) : IAsyncLifetime, IDisposable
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
    public async Task Toplu_sorgu_raporlari_okur_hatalari_isyeri_bazinda_raporlar_ve_kisisel_veriyi_korur()
    {
        var (tenant, yonetici) = await KiraciVeYonetici(F);
        var vkn = VergiNo();
        var (s1, s2, s3, s4) = (Sicil(), Sicil(), Sicil(), Sicil());
        var csv = $"""
            Şirket Unvanı;Vergi No;İşyeri Sicil No;İşyeri Unvanı;Kullanıcı Kodu;Ek Kod;İşyeri Şifresi;Sistem Şifresi
            Vizite Ltd;{vkn};{s1};Raporlu;{SahteTc};50;{SahteSgkSunucusu.DogruSifre};
            ;{vkn};{s2};Hatalı Şifre;{SahteTc};51;Sahte-Yanlis-Sifre;
            ;{vkn};{s3};Raporsuz;{SahteTc};52;{SahteSgkSunucusu.BosRaporSifresi};
            ;{vkn};{s4};Bilgisiz;;;;
            """;
        await IceAktar(yonetici, csv);

        var bas = await yonetici.PostAsJsonAsync(U("/api/v1/vizite/sorgular"), new { });
        Assert.Equal(HttpStatusCode.Accepted, bas.StatusCode);
        var sorgu = await Json(bas);
        Assert.Equal(3, sorgu.GetProperty("toplam").GetInt32()); // Bilgisiz işyeri alınmaz.
        Assert.Equal(HttpStatusCode.Conflict, (await yonetici.PostAsJsonAsync(U("/api/v1/vizite/sorgular"), new { })).StatusCode);

        await F.Services.GetRequiredService<ViziteSorguKuyrugu>().TurAsync(default);

        var son = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/vizite/sorgular/son"));
        Assert.Equal("Tamamlandi", son.GetProperty("durum").GetString());
        Assert.Equal(3, son.GetProperty("biten").GetInt32());
        Assert.Equal(2, son.GetProperty("basarili").GetInt32());
        Assert.Equal(1, son.GetProperty("hatali").GetInt32());
        Assert.Equal(2, son.GetProperty("raporSayisi").GetInt32());
        var hatali = son.GetProperty("isyerleri").EnumerateArray().Single(x => x.GetProperty("isyeriUnvan").GetString() == "Hatalı Şifre");
        Assert.Equal("HataliKimlik", hatali.GetProperty("sonuc").GetString());
        Assert.Equal("105", hatali.GetProperty("sgkHataKodu").GetString());

        var raporlar = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/vizite/raporlar"));
        var metin = raporlar.GetRawText();
        Assert.Equal(2, raporlar.GetProperty("toplam").GetInt32());
        Assert.DoesNotContain(SahteSgkSunucusu.RaporTc, metin, StringComparison.Ordinal);
        var ilk = raporlar.GetProperty("kayitlar")[0];
        Assert.Equal("900001", ilk.GetProperty("medulaRaporId").GetString());
        Assert.Equal("*********78", ilk.GetProperty("tcKimlikNoMaskeli").GetString());
        Assert.Equal(SahteSgkSunucusu.RaporAdSoyad, ilk.GetProperty("adSoyad").GetString());
        Assert.Equal("2026-12-06", ilk.GetProperty("isbasiKontrol").GetString());
        Assert.Equal(JsonValueKind.Null, raporlar.GetProperty("kayitlar")[1].GetProperty("isbasiKontrol").ValueKind);

        // Veritabanında ve çağrı logunda TC / ad soyad düz metin yok; SGK'ya yalnızca okuma metotları gitti.
        await using var conn = new NpgsqlConnection(pg.AdminConnectionString);
        await conn.OpenAsync();
        foreach (var sql in new[]
        {
            $"SELECT coalesce(string_agg(coalesce(request_masked,'') || ' ' || coalesce(response_masked,''), ' '), '') FROM sgk_call_logs WHERE tenant_id = '{tenant}'",
            $"SELECT coalesce(string_agg(encode(coalesce(national_id_enc,'') || coalesce(full_name_enc,''), 'escape') || coalesce(national_id_last_digits,''), ' '), '') FROM vizite_reports WHERE tenant_id = '{tenant}'",
            $"SELECT coalesce(string_agg(details::text, ' '), '') FROM audit_log WHERE tenant_id = '{tenant}'",
        })
        {
            await using var cmd = new NpgsqlCommand(sql, conn);
            var d = (string)(await cmd.ExecuteScalarAsync())!;
            Assert.DoesNotContain(SahteSgkSunucusu.RaporTc, d, StringComparison.Ordinal);
            Assert.DoesNotContain(SahteSgkSunucusu.RaporAdSoyad, d, StringComparison.Ordinal);
            Assert.DoesNotContain(SahteSgkSunucusu.DogruSifre, d, StringComparison.Ordinal);
        }

        await using (var cmd = new NpgsqlCommand($"SELECT string_agg(DISTINCT operation, ',' ORDER BY operation) FROM sgk_call_logs WHERE tenant_id = '{tenant}'", conn))
        {
            Assert.Equal("raporAramaTarihile,wsLogin", (string)(await cmd.ExecuteScalarAsync())!);
        }

        // İkinci sorgu raporları çoğaltmaz.
        Assert.Equal(HttpStatusCode.Accepted, (await yonetici.PostAsJsonAsync(U("/api/v1/vizite/sorgular"), new { })).StatusCode);
        await F.Services.GetRequiredService<ViziteSorguKuyrugu>().TurAsync(default);
        Assert.Equal(2, (await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/vizite/raporlar"))).GetProperty("toplam").GetInt32());

        // Vizite'de artık görünmeyen (kapanmış) raporların yerel kopyası silinir.
        var raporlu = son.GetProperty("isyerleri").EnumerateArray().Single(x => x.GetProperty("isyeriUnvan").GetString() == "Raporlu").GetProperty("isyeriId").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await yonetici.PutAsJsonAsync(U($"/api/v1/isyerleri/{raporlu}/sgk-kimlik"), new { isyeriSifresi = SahteSgkSunucusu.BosRaporSifresi })).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await yonetici.PostAsJsonAsync(U("/api/v1/vizite/sorgular"), new { })).StatusCode);
        await F.Services.GetRequiredService<ViziteSorguKuyrugu>().TurAsync(default);
        Assert.Equal(0, (await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/vizite/raporlar"))).GetProperty("toplam").GetInt32());

        // Başka kiracı göremez.
        var (_, baska) = await KiraciVeYonetici(F);
        Assert.Equal(0, (await baska.GetFromJsonAsync<JsonElement>(U("/api/v1/vizite/raporlar"))).GetProperty("toplam").GetInt32());
        Assert.Equal(HttpStatusCode.NoContent, (await baska.GetAsync(U("/api/v1/vizite/sorgular/son"))).StatusCode);
    }

    private static async Task IceAktar(HttpClient c, string csv)
    {
        var icerik = new MultipartFormDataContent();
        var dosya = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        dosya.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        icerik.Add(dosya, "dosya", "isyerleri.csv");
        var r = await Json(await c.PostAsync(U("/api/v1/ice-aktarma/isyerleri?kaydet=true"), icerik));
        Assert.True(r.GetProperty("kaydedildi").GetBoolean(), r.GetRawText());
    }
}
