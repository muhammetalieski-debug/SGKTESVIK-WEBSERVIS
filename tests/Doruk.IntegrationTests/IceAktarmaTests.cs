using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Npgsql;
using static Doruk.IntegrationTests.KimlikYardim;

namespace Doruk.IntegrationTests;

/// <summary>Toplu işyeri ve SGK giriş bilgisi içe aktarma. Tüm TC numaraları ve şifreler sahtedir.</summary>
[Collection(PostgresTestGrubu.Ad)]
public sealed class IceAktarmaTests(PostgresFixture pg) : IAsyncLifetime, IDisposable
{
    private const string SahteTc = "10000000146";
    private const string IsyeriSifresi = "Sahte-Ice-Aktarma-1";
    private const string SistemSifresi = "Sahte-Ice-Aktarma-2";
    private const string Baslik = "Şirket Unvanı;Vergi No;İşyeri Sicil No;İşyeri Unvanı;Kullanıcı Kodu;Ek Kod;İşyeri Şifresi;Sistem Şifresi";
    private readonly KimlikFactory _factory = new(pg, superTotpZorunlu: false);

    public Task InitializeAsync() => HazirlaAsync(_factory);

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Onizleme_kaydetmez_kayit_sifreleri_kasaya_yazar_ve_hic_dondurmez()
    {
        var (tenant, yonetici) = await KiraciVeYonetici(_factory);
        var vkn = VergiNo();
        var s1 = Sicil();
        var s2 = Sicil();
        var csv = $"{Baslik}\n\"Toplu, Ltd\";{vkn};{s1};Merkez;{SahteTc};50;{IsyeriSifresi};{SistemSifresi}\n;{vkn};{s2};Şube;;;;\n";

        var onizleme = await Gonder(yonetici, csv, kaydet: false);
        var metin = await onizleme.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, onizleme.StatusCode);
        Gizli(metin);
        var j = JsonDocument.Parse(metin).RootElement;
        Assert.False(j.GetProperty("kaydedildi").GetBoolean());
        Assert.Equal(1, j.GetProperty("yeniSirket").GetInt32());
        Assert.Equal(2, j.GetProperty("yeniIsyeri").GetInt32());
        Assert.Equal(1, j.GetProperty("kimlikYazilanIsyeri").GetInt32());
        Assert.Equal(0, await Sayi(tenant, "workplaces"));

        var kayit = Json(await Gonder(yonetici, csv, kaydet: true));
        Assert.True((await kayit).GetProperty("kaydedildi").GetBoolean());
        Assert.Equal(2, await Sayi(tenant, "workplaces"));
        Assert.Equal(1, await Sayi(tenant, "workplace_sgk_credentials"));

        // Kasada düz metin yok; denetim kaydı yalnızca sayıları içerir.
        await using var conn = new NpgsqlConnection(pg.AdminConnectionString);
        await conn.OpenAsync();
        await using (var cmd = new NpgsqlCommand($"SELECT encode(coalesce(username_enc,'') || coalesce(extra_user_code_enc,'') || coalesce(workplace_password_enc,'') || coalesce(system_password_enc,''), 'escape') FROM workplace_sgk_credentials WHERE tenant_id = '{tenant}'", conn))
        {
            Gizli((string)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand($"SELECT details::text FROM audit_log WHERE tenant_id = '{tenant}' AND action = 'isyeri.ice_aktar'", conn))
        {
            var d = (string)(await cmd.ExecuteScalarAsync())!;
            Gizli(d);
            Assert.Contains("\"yeniIsyeri\": 2", d, StringComparison.Ordinal);
        }

        // Tekrar yüklemede işyerleri güncellenir, çoğaltılmaz.
        var tekrar = await Json(await Gonder(yonetici, $"{Baslik}\n;{vkn};{s2};;{SahteTc};51;{IsyeriSifresi};\n", kaydet: true));
        Assert.Equal(0, tekrar.GetProperty("yeniIsyeri").GetInt32());
        Assert.Equal(1, tekrar.GetProperty("guncellenenIsyeri").GetInt32());
        Assert.Equal(2, await Sayi(tenant, "workplace_sgk_credentials"));
    }

    [Fact]
    public async Task Hatali_satir_varsa_hicbiri_kaydedilmez_ve_hata_degeri_icermez()
    {
        var (tenant, yonetici) = await KiraciVeYonetici(_factory);
        var sicil = Sicil();
        const string hataliTc = "98765X";
        var csv = $"{Baslik}\nA Ltd;{VergiNo()};{sicil};A;;;;\nB Ltd;{VergiNo()};{sicil};B;{hataliTc};;;\nC Ltd;123;5,2E+25;C;;;;\n";

        var r = await Gonder(yonetici, csv, kaydet: true);
        var metin = await r.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.DoesNotContain(hataliTc, metin, StringComparison.Ordinal);
        var j = JsonDocument.Parse(metin).RootElement;
        Assert.False(j.GetProperty("kaydedildi").GetBoolean());
        Assert.Equal(2, j.GetProperty("hataliSatir").GetInt32());
        var satirlar = j.GetProperty("satirlar").EnumerateArray().ToList();
        Assert.Contains(satirlar[1].GetProperty("hatalar").EnumerateArray(), h => h.GetString()!.Contains("birden fazla", StringComparison.Ordinal));
        Assert.Contains(satirlar[2].GetProperty("hatalar").EnumerateArray(), h => h.GetString()!.Contains("Metin", StringComparison.Ordinal));
        Assert.Equal(0, await Sayi(tenant, "workplaces"));
    }

    [Fact]
    public async Task Yalnizca_kiraci_yoneticisi_kullanabilir_ve_sablon_indirilir()
    {
        var (_, yonetici) = await KiraciVeYonetici(_factory);
        var sablon = await yonetici.GetAsync(U("/api/v1/ice-aktarma/isyerleri/sablon"));
        Assert.Equal(HttpStatusCode.OK, sablon.StatusCode);
        Assert.StartsWith(Baslik, Encoding.UTF8.GetString(await sablon.Content.ReadAsByteArrayAsync()).TrimStart('﻿'), StringComparison.Ordinal);

        var eposta = $"ia-uzman-{Guid.NewGuid():N}@a.test";
        await KullaniciOlustur(yonetici, eposta, Doruk.Infrastructure.Kimlik.Roller.Uzman);
        var c = _factory.Tarayici();
        await Giris(c, eposta, Parola);
        await ParolaDegistir(c, Parola, "Ia-Uzman-Parola-1");
        Assert.Equal(HttpStatusCode.Forbidden, (await Gonder(c, $"{Baslik}\n", kaydet: false)).StatusCode);
    }

    private static Task<HttpResponseMessage> Gonder(HttpClient c, string csv, bool kaydet)
    {
        var icerik = new MultipartFormDataContent();
        var dosya = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        dosya.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        icerik.Add(dosya, "dosya", "isyerleri.csv");
        return c.PostAsync(U($"/api/v1/ice-aktarma/isyerleri?kaydet={(kaydet ? "true" : "false")}"), icerik);
    }

    private async Task<long> Sayi(Guid tenant, string tablo)
    {
        await using var conn = new NpgsqlConnection(pg.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"SELECT count(*) FROM {tablo} WHERE tenant_id = '{tenant}'", conn);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private static void Gizli(string metin)
    {
        foreach (var g in new[] { SahteTc, IsyeriSifresi, SistemSifresi })
        {
            Assert.DoesNotContain(g, metin, StringComparison.Ordinal);
        }
    }
}
