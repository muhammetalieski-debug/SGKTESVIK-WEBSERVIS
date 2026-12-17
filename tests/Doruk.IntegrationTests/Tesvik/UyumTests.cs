using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using static Doruk.IntegrationTests.KimlikYardim;

namespace Doruk.IntegrationTests.Tesvik;

/// <summary>SGK borç takibi (ana işveren + alt işveren), iş kazası bildirim süresi ve 4447 Ek 4 yıllık değerlendirmesi. Veriler sentetiktir.</summary>
[Collection(PostgresTestGrubu.Ad)]
public sealed class UyumTests(PostgresFixture pg) : IAsyncLifetime, IDisposable
{
    private KimlikFactory? _factory;

    private KimlikFactory F => _factory ??= new KimlikFactory(pg, superTotpZorunlu: false);

    public Task InitializeAsync() => HazirlaAsync(F);

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _factory?.Dispose();

    private static Task<HttpResponseMessage> Yukle(HttpClient c, string yol, string metin, string ad)
    {
        var icerik = new MultipartFormDataContent();
        var dosya = new ByteArrayContent(Encoding.UTF8.GetBytes(metin));
        dosya.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        icerik.Add(dosya, "dosya", ad);
        return c.PostAsync(U(yol), icerik);
    }

    /// <summary>Ana işveren ve aynı sicilin alt işveren (taşeron) kaydını oluşturur.</summary>
    private static async Task<(string Ana, string Alt)> AnaVeAltIsveren(HttpClient yonetici)
    {
        var ana = Sicil();
        var alt = ana[..23] + "001";
        var vkn = VergiNo();
        var csv = "Şirket Unvanı;Vergi No;İşyeri Sicil No;İşyeri Unvanı\n"
            + $"Sentetik İnşaat AŞ;{vkn};{ana};Merkez şantiye\n;{vkn};{alt};Taşeron Sentetik Ltd\n";
        var r = await Yukle(yonetici, "/api/v1/ice-aktarma/isyerleri?kaydet=true", csv, "isyerleri.csv");
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
        return (ana, alt);
    }

    private static async Task<Guid> IsyeriId(HttpClient c, string sicil)
    {
        var liste = await c.GetFromJsonAsync<JsonElement>(U("/api/v1/panel/isyerleri?boyut=200"));
        return liste.GetProperty("kayitlar").EnumerateArray().First(x => x.GetProperty("sicilNo").GetString() == sicil).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Borclar_ana_isveren_altinda_toplanir_excelden_yuklenir_ve_kiraci_disina_cikmaz()
    {
        var (_, yonetici) = await KiraciVeYonetici(F);
        var (ana, alt) = await AnaVeAltIsveren(yonetici);
        var anaId = await IsyeriId(yonetici, ana);
        var altId = await IsyeriId(yonetici, alt);

        var gecmis = await Json(await yonetici.PostAsJsonAsync(U("/api/v1/tesvik/borclar"),
            new { isyeriId = anaId, tur = "Prim", tutar = 1000.50m, vade = "2025-01-31", donem = 202412, yapilandirildi = false }));
        Assert.Equal("VadesiGecti", gecmis.GetProperty("durum").GetString());
        Assert.Equal("ELLE", gecmis.GetProperty("kaynak").GetString());
        await yonetici.PostAsJsonAsync(U("/api/v1/tesvik/borclar"),
            new { isyeriId = altId, tur = "GecikmeCezasi", tutar = 200m, vade = "2025-02-28", yapilandirildi = true });

        // Geçersiz tutar reddedilir.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await yonetici.PostAsJsonAsync(U("/api/v1/tesvik/borclar"), new { isyeriId = anaId, tur = "Prim", tutar = 0m, vade = "2025-01-31" })).StatusCode);

        // Excel: hatalı satır varken kaydetmez, düzeltilince kaydeder.
        var hatali = $"İşyeri Sicil No;Borç Türü;Dönem;Tutar;Vade\n{alt};Prim;2025/03;3.000,00;30.04.2025\n99999999999999999999999999;Prim;;5;30.04.2025\n";
        var onizleme = await Json(await Yukle(yonetici, "/api/v1/tesvik/borclar/ice-aktar?kaydet=true", hatali, "borc.csv"));
        Assert.False(onizleme.GetProperty("kaydedildi").GetBoolean());
        Assert.Equal(1, onizleme.GetProperty("hataliSatir").GetInt32());
        var dogru = $"İşyeri Sicil No;Borç Türü;Dönem;Tutar;Vade\n{alt};İşsizlik primi;2025/03;3.000,00;30.04.2025\n";
        var kayit = await Json(await Yukle(yonetici, "/api/v1/tesvik/borclar/ice-aktar?kaydet=true", dogru, "borc.csv"));
        Assert.True(kayit.GetProperty("kaydedildi").GetBoolean(), kayit.GetRawText());

        var ozet = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/tesvik/borclar/ozet"));
        var satir = Assert.Single(ozet.GetProperty("satirlar").EnumerateArray());
        Assert.Equal(ana[..23], satir.GetProperty("anaIsverenAnahtari").GetString());
        Assert.Equal("Merkez şantiye", satir.GetProperty("anaIsverenUnvan").GetString());
        Assert.Equal(1, satir.GetProperty("altIsverenSayisi").GetInt32());
        Assert.Equal(4200.50m, satir.GetProperty("acikToplam").GetDecimal());
        Assert.Equal(4000.50m, satir.GetProperty("vadesiGecen").GetDecimal()); // yapılandırılan hariç
        Assert.Equal(3200m, satir.GetProperty("altIsverenAcik").GetDecimal());

        // Ödeme girilince kapanır.
        var id = gecmis.GetProperty("id").GetGuid();
        var odendi = await Json(await yonetici.PutAsJsonAsync(U($"/api/v1/tesvik/borclar/{id}"),
            new { isyeriId = anaId, tur = "Prim", tutar = 1000.50m, vade = "2025-01-31", donem = 202412, yapilandirildi = false, odemeTarihi = "2025-02-10" }));
        Assert.Equal("Odendi", odendi.GetProperty("durum").GetString());
        var acik = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/tesvik/borclar?sadeceAcik=true"));
        Assert.Equal(2, acik.GetArrayLength());

        // Başka kiracı göremez ve değiştiremez.
        var (_, baska) = await KiraciVeYonetici(F);
        Assert.Equal(0, (await baska.GetFromJsonAsync<JsonElement>(U("/api/v1/tesvik/borclar"))).GetArrayLength());
        Assert.Empty((await baska.GetFromJsonAsync<JsonElement>(U("/api/v1/tesvik/borclar/ozet"))).GetProperty("satirlar").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await baska.DeleteAsync(U($"/api/v1/tesvik/borclar/{id}"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await baska.PostAsJsonAsync(U("/api/v1/tesvik/borclar"),
            new { isyeriId = anaId, tur = "Prim", tutar = 1m, vade = "2025-01-31" })).StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden
            ? HttpStatusCode.NotFound : HttpStatusCode.OK);
    }

    [Fact]
    public async Task Is_kazasi_bildirim_suresi_is_gunuyle_izlenir()
    {
        var (_, yonetici) = await KiraciVeYonetici(F);
        var (ana, _) = await AnaVeAltIsveren(yonetici);
        var isyeriId = await IsyeriId(yonetici, ana);

        // 10.12.2026 perşembe → 3 iş günü: cuma, pazartesi, salı = 15.12.2026.
        var kaza = await Json(await yonetici.PostAsJsonAsync(U("/api/v1/tesvik/is-kazalari"),
            new { isyeriId, kazaZamani = "2026-12-10T09:30:00+03:00", sonuc = "GeciciIsGoremezlik", bildirimTarihi = "2026-12-16" }));
        Assert.Equal("2026-12-15", kaza.GetProperty("sonBildirimGunu").GetString());
        Assert.Equal("GecBildirildi", kaza.GetProperty("durum").GetString());
        Assert.False(kaza.GetProperty("agir").GetBoolean());

        var bildirilmemis = await Json(await yonetici.PostAsJsonAsync(U("/api/v1/tesvik/is-kazalari"),
            new { isyeriId, kazaZamani = "2026-01-05T10:00:00+03:00", sonuc = "Olum" }));
        Assert.Equal("SuresiGecti", bildirilmemis.GetProperty("durum").GetString());
        Assert.True(bildirilmemis.GetProperty("agir").GetBoolean());

        Assert.Equal(HttpStatusCode.BadRequest, (await yonetici.PostAsJsonAsync(U("/api/v1/tesvik/is-kazalari"),
            new { isyeriId, kazaZamani = DateTimeOffset.UtcNow.AddDays(2), sonuc = "Yaralanma" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await yonetici.PostAsJsonAsync(U("/api/v1/tesvik/is-kazalari"),
            new { isyeriId, kazaZamani = "2026-12-10T09:30:00+03:00", sonuc = "Yaralanma", bildirimTarihi = "2026-12-01" })).StatusCode);

        var bekleyen = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/tesvik/is-kazalari?sadeceBekleyen=true"));
        Assert.Equal(1, bekleyen.GetArrayLength());
        var uyum = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/tesvik/uyum-ozeti"));
        Assert.Equal(1, uyum.GetProperty("kazaGeciken").GetInt32());

        var (_, baska) = await KiraciVeYonetici(F);
        Assert.Equal(0, (await baska.GetFromJsonAsync<JsonElement>(U("/api/v1/tesvik/is-kazalari"))).GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await baska.DeleteAsync(U($"/api/v1/tesvik/is-kazalari/{kaza.GetProperty("id").GetGuid()}"))).StatusCode);
    }

    [Fact]
    public async Task Ek4_yillik_degerlendirme_aylik_calisan_ve_agir_kazayi_denetler()
    {
        var (_, yonetici) = await KiraciVeYonetici(F);
        var (ana, _) = await AnaVeAltIsveren(yonetici);
        var isyeriId = await IsyeriId(yonetici, ana);
        var r = new Random(7);
        var kisiler = Enumerable.Range(0, 11)
            .Select(i => new SentetikAphb.Kisi(SentetikAphb.Tc(r), $"Ek4{i}", new DateOnly(2024, 1, 1), new DateOnly(1985, 1, 1), "E", false, false, "05510", 40000m))
            .ToList();
        var sb = new StringBuilder(SentetikAphb.Baslik + "\n");
        SentetikAphb.Yaz(sb, ana, kisiler, 2025, 1, 12);
        var yukle = await Json(await Yukle(yonetici, "/api/v1/tesvik/aphb?kaydet=true", sb.ToString(), "aphb.csv"));
        Assert.True(yukle.GetProperty("kaydedildi").GetBoolean(), yukle.GetRawText());

        // Tehlike sınıfı girilmeden işyeri değerlendirmeye girmez.
        var bos = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/tesvik/ek4?yil=2025"));
        Assert.Empty(bos.GetProperty("sirketler").EnumerateArray());

        Assert.Equal(HttpStatusCode.OK, (await yonetici.PutAsJsonAsync(U($"/api/v1/tesvik/isyerleri/{isyeriId}/profil"),
            new { borcDurumu = "Yok", tehlikeSinifi = "CokTehlikeli", isgKatipSozlesmesi = true, agirIsKazasiSon3Yil = false })).StatusCode);
        var rapor = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/tesvik/ek4?yil=2025"));
        var sirket = Assert.Single(rapor.GetProperty("sirketler").EnumerateArray());
        Assert.Equal("Uygun", sirket.GetProperty("aylikSart").GetString());
        Assert.All(sirket.GetProperty("aylar").EnumerateArray(), a => Assert.Equal(11, a.GetProperty("calisan").GetInt32()));
        var isyeri = Assert.Single(sirket.GetProperty("isyerleri").EnumerateArray());
        Assert.Equal("Uygun", isyeri.GetProperty("durum").GetString());
        Assert.Equal(11 * 12 * 40000m * 0.01m, isyeri.GetProperty("tahminiYillikKazanc").GetDecimal());
        Assert.Equal("2026-01-01", isyeri.GetProperty("onerilenBaslangic").GetString());
        Assert.Equal("2028-12-31", isyeri.GetProperty("onerilenBitis").GetString());

        // Aylık sayı eksik yıl: veri yok → kontrol bekliyor.
        var eksik = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/tesvik/ek4?yil=2024"));
        Assert.Equal("KontrolBekliyor", eksik.GetProperty("sirketler")[0].GetProperty("aylikSart").GetString());

        var bas = await Json(await yonetici.PostAsync(U($"/api/v1/tesvik/ek4/isyerleri/{isyeriId}/baslangic?yil=2025"), null));
        Assert.Equal("2026-01-01", bas.GetProperty("baslangic").GetString());
        var profil = await yonetici.GetFromJsonAsync<JsonElement>(U($"/api/v1/tesvik/isyerleri/{isyeriId}/profil"));
        Assert.Equal("2026-01-01", profil.GetProperty("ek4Baslangic").GetString());
        Assert.Equal(1, (await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/tesvik/uyum-ozeti"))).GetProperty("ek4Aktif").GetInt32());

        // Ağır iş kazası kaydı → uygun değil; başlangıç kaydedilemez.
        await yonetici.PostAsJsonAsync(U("/api/v1/tesvik/is-kazalari"), new { isyeriId, kazaZamani = "2024-06-03T08:00:00+03:00", sonuc = "SurekliIsGoremezlik" });
        var sonra = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/tesvik/ek4?yil=2025"));
        var i2 = sonra.GetProperty("sirketler")[0].GetProperty("isyerleri")[0];
        Assert.Equal("UygunDegil", i2.GetProperty("durum").GetString());
        Assert.Equal(1, i2.GetProperty("agirKazaSayisi").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await yonetici.PostAsync(U($"/api/v1/tesvik/ek4/isyerleri/{isyeriId}/baslangic?yil=2025"), null)).StatusCode);
    }
}
