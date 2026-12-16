using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Xunit.Abstractions;
using static Doruk.IntegrationTests.KimlikYardim;

namespace Doruk.IntegrationTests.Tesvik;

/// <summary>
/// APHB içe aktarma → işyeri profili → en avantajlı teşvik analizi → rapor. Bütün kişi verileri sentetiktir.
/// Beklenen tutarlar destekal.sgk.gov.tr 2026 tablolarındandır (SPEK alt sınırı 33.030 TL).
/// </summary>
[Collection(PostgresTestGrubu.Ad)]
public sealed class TesvikAnalizTests(PostgresFixture pg, ITestOutputHelper cikti) : IAsyncLifetime, IDisposable
{
    private KimlikFactory? _factory;

    private KimlikFactory F => _factory ??= new KimlikFactory(pg, superTotpZorunlu: false);

    public Task InitializeAsync() => HazirlaAsync(F);

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _factory?.Dispose();

    private static async Task<string> IsyeriOlustur(HttpClient yonetici, int adet, List<string> siciller)
    {
        var vkn = VergiNo();
        var sb = new StringBuilder("Şirket Unvanı;Vergi No;İşyeri Sicil No;İşyeri Unvanı\n");
        for (var i = 0; i < adet; i++)
        {
            var s = Sicil();
            siciller.Add(s);
            sb.Append(i == 0 ? "Sentetik AŞ" : string.Empty).Append(';').Append(vkn).Append(';').Append(s).Append(";Şantiye ").Append(i + 1).Append('\n');
        }

        var r = await Yukle(yonetici, "/api/v1/ice-aktarma/isyerleri?kaydet=true", sb.ToString(), "isyerleri.csv");
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
        return vkn;
    }

    private static Task<HttpResponseMessage> Yukle(HttpClient c, string yol, string metin, string ad)
    {
        var icerik = new MultipartFormDataContent();
        var dosya = new ByteArrayContent(Encoding.UTF8.GetBytes(metin));
        dosya.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        icerik.Add(dosya, "dosya", ad);
        return c.PostAsync(U(yol), icerik);
    }

    private static object TamProfil => new
    {
        imalatSektoru = false,
        kamu = false,
        ihaleIsi = false,
        borcDurumu = "Yok",
        kayitDisiTespit = false,
        topluIsSozlesmesi = false,
        linyitTaskomuru = false,
    };

    private static async Task<Guid> IsyeriId(HttpClient c, string sicil)
    {
        var liste = await c.GetFromJsonAsync<JsonElement>(U("/api/v1/panel/isyerleri?boyut=200"));
        return liste.GetProperty("kayitlar").EnumerateArray().First(x => x.GetProperty("sicilNo").GetString() == sicil).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Aphb_yuklenir_en_avantajli_tesvik_hesaplanir_ve_kontenjan_uygulanir()
    {
        var (_, yonetici) = await KiraciVeYonetici(F);
        var siciller = new List<string>();
        await IsyeriOlustur(yonetici, 1, siciller);
        var r = new Random(42);
        var kisiler = new List<SentetikAphb.Kisi>();
        for (var i = 0; i < 15; i++)
        {
            kisiler.Add(new(SentetikAphb.Tc(r), $"Taban{i}", new DateOnly(2025, 1, 1), new DateOnly(1980, 1, 1), "E", false, false, "05510", 33030m));
        }

        kisiler.Add(new(SentetikAphb.Tc(r), "Engelli", new DateOnly(2025, 1, 1), new DateOnly(1985, 1, 1), "K", true, false, "05510", 33030m));
        for (var i = 0; i < 5; i++)
        {
            kisiler.Add(new(SentetikAphb.Tc(r), $"Yeni{i}", new DateOnly(2026, 12, 1), new DateOnly(2000, 3, 1), "K", false, true, "05510", 33030m));
        }

        var sb = new StringBuilder(SentetikAphb.Baslik + "\n");
        SentetikAphb.Yaz(sb, siciller[0], kisiler, 2026, 6, 12);

        // Önizleme: kaydetmez.
        var onizleme = await Json(await Yukle(yonetici, "/api/v1/tesvik/aphb", sb.ToString(), "aphb.csv"));
        Assert.False(onizleme.GetProperty("kaydedildi").GetBoolean());
        Assert.Equal(0, onizleme.GetProperty("hataliSatir").GetInt32());
        Assert.Equal(21, onizleme.GetProperty("personelSayisi").GetInt32());

        var kayit = await Json(await Yukle(yonetici, "/api/v1/tesvik/aphb?kaydet=true", sb.ToString(), "aphb.csv"));
        Assert.True(kayit.GetProperty("kaydedildi").GetBoolean(), kayit.GetRawText());
        Assert.Equal(21, kayit.GetProperty("yeniPersonel").GetInt32());
        Assert.Equal((16 * 7) + 5, kayit.GetProperty("yeniHizmet").GetInt32());

        // Aynı dosya tekrar: personel ve satırlar çoğalmaz, güncellenir.
        var tekrar = await Json(await Yukle(yonetici, "/api/v1/tesvik/aphb?kaydet=true", sb.ToString(), "aphb.csv"));
        Assert.Equal(0, tekrar.GetProperty("yeniPersonel").GetInt32());
        Assert.Equal(0, tekrar.GetProperty("yeniHizmet").GetInt32());

        var isyeriId = await IsyeriId(yonetici, siciller[0]);

        // Profil girilmeden: kontrol bekler, kazanç sayılmaz.
        var eksik = await Json(await yonetici.PostAsJsonAsync(U("/api/v1/tesvik/analizler"), new { donem = "2026/12" }));
        Assert.Equal(0, eksik.GetProperty("uygunSayisi").GetInt32());
        Assert.Equal(0m, eksik.GetProperty("kacirilanToplam").GetDecimal());
        Assert.True(eksik.GetProperty("kontrolBekleyen").GetInt32() > 0);

        Assert.Equal(HttpStatusCode.OK, (await yonetici.PutAsJsonAsync(U($"/api/v1/tesvik/isyerleri/{isyeriId}/profil"), TamProfil)).StatusCode);
        var analiz = await Json(await yonetici.PostAsJsonAsync(U("/api/v1/tesvik/analizler"), new { donem = "2026/12" }));
        Assert.Equal(21, analiz.GetProperty("personelSayisi").GetInt32());
        Assert.Equal(21, analiz.GetProperty("tesvikliPersonel").GetInt32());
        Assert.Equal(6, analiz.GetProperty("uygunSayisi").GetInt32());
        Assert.Equal(6 * (7184.03m - 660.60m), analiz.GetProperty("kacirilanToplam").GetDecimal());
        Assert.Equal(21 * 660.60m, analiz.GetProperty("mevcutToplam").GetDecimal());

        var rapor = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/tesvik/rapor?sadeceKazanc=true"));
        Assert.Equal(6, rapor.GetProperty("toplam").GetInt32());
        var satirlar = rapor.GetProperty("satirlar").EnumerateArray().ToList();
        Assert.Equal(5, satirlar.Count(s => s.GetProperty("onerilenKanun").GetString() == "06111"));
        var engelli = Assert.Single(satirlar, s => s.GetProperty("onerilenKanun").GetString() == "14857");
        Assert.Equal("Engelli Sentetik", engelli.GetProperty("adSoyad").GetString());
        Assert.Equal(11, engelli.GetProperty("tcKimlikNo").GetString()!.Length);
        var yeni = satirlar.First(s => s.GetProperty("onerilenKanun").GetString() == "06111");
        Assert.Equal(24, yeni.GetProperty("kalanSureAy").GetInt32());
        Assert.Equal("05510", yeni.GetProperty("mevcutKanun").GetString());

        var isyerleri = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/tesvik/analizler/isyerleri"));
        var isy = Assert.Single(isyerleri.EnumerateArray());
        Assert.Equal(16m, isy.GetProperty("altiAylikOrtalama").GetDecimal());
        Assert.Equal(5, isy.GetProperty("ilaveKontenjan").GetInt32());

        var csvBayt = await yonetici.GetByteArrayAsync(U("/api/v1/tesvik/rapor.csv"));
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, csvBayt[..3]);
        var csv = Encoding.UTF8.GetString(csvBayt, 3, csvBayt.Length - 3);
        Assert.StartsWith("TCKN;Ad Soyad;İşyeri;SGK Sicili", csv, StringComparison.Ordinal);
        Assert.Contains("Engelli Sentetik", csv, StringComparison.Ordinal);

        var secenek = await yonetici.GetFromJsonAsync<JsonElement>(U($"/api/v1/tesvik/satirlar/{engelli.GetProperty("id").GetGuid()}/secenekler"));
        Assert.Contains(secenek.EnumerateArray(), s => s.GetProperty("kod").GetString() == "05510");
        Assert.Contains(secenek.EnumerateArray(), s => s.GetProperty("durum").GetString() == "Uygun");

        var personel = await yonetici.GetFromJsonAsync<JsonElement>(U($"/api/v1/tesvik/personeller/{engelli.GetProperty("personelId").GetGuid()}"));
        Assert.True(personel.GetProperty("engelli").GetBoolean());
        Assert.Equal(engelli.GetProperty("tcKimlikNo").GetString()![^2..], personel.GetProperty("tcSonHaneler").GetString()![^2..]);
        Assert.False(personel.TryGetProperty("tcKimlikNo", out _));

        // Başka kiracı bu analizi ve personeli görmez.
        var (_, baska) = await KiraciVeYonetici(F);
        var bos = await baska.GetFromJsonAsync<JsonElement>(U("/api/v1/tesvik/rapor"));
        Assert.Equal(0, bos.GetProperty("toplam").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await baska.GetAsync(U($"/api/v1/tesvik/satirlar/{engelli.GetProperty("id").GetGuid()}/secenekler"))).StatusCode);
    }

    [Fact]
    public async Task Hizmet_listesi_donem_araligi_ve_taseron_secimiyle_excele_aktarilir()
    {
        var (_, yonetici) = await KiraciVeYonetici(F);
        var ana = Sicil();
        var taseron = ana[..23] + "001";
        var isyerleri = $"Şirket Unvanı;Vergi No;İşyeri Sicil No;İşyeri Unvanı\nAna AŞ;{VergiNo()};{ana};Merkez\nTaşeron Ltd;{VergiNo()};{taseron};Şantiye (taşeron)\n";
        Assert.True((await Yukle(yonetici, "/api/v1/ice-aktarma/isyerleri?kaydet=true", isyerleri, "isyerleri.csv")).IsSuccessStatusCode);

        var r = new Random(5);
        var sb = new StringBuilder(SentetikAphb.Baslik).AppendLine();
        var dogum = new DateOnly(1990, 1, 1);
        SentetikAphb.Yaz(sb, ana, [new(SentetikAphb.Tc(r), "Ana0", new DateOnly(2025, 1, 1), dogum, "K", false, false, "05510", 33030m),
            new(SentetikAphb.Tc(r), "Ana1", new DateOnly(2025, 1, 1), dogum, "E", false, false, "00000", 40000m)], 2025, 11, 12);
        SentetikAphb.Yaz(sb, ana, [new(SentetikAphb.Tc(r), "Ana2", new DateOnly(2025, 1, 1), dogum, "K", false, false, "05510", 33030m)], 2026, 1, 3);
        SentetikAphb.Yaz(sb, taseron, [new(SentetikAphb.Tc(r), "Taseron0", new DateOnly(2025, 1, 1), dogum, "E", false, false, "05510", 33030m)], 2026, 1, 3);
        var yukle = await Json(await Yukle(yonetici, "/api/v1/tesvik/aphb?kaydet=true", sb.ToString(), "hizmet.csv"));
        Assert.True(yukle.GetProperty("kaydedildi").GetBoolean(), yukle.ToString());

        // 2025/12 – 2026/02: ana işverende 2 kişi × 1 ay + 1 kişi × 2 ay, taşeronda 1 kişi × 2 ay.
        var dahil = Sayfalar(await yonetici.GetByteArrayAsync(U("/api/v1/tesvik/hizmet-listesi.xlsx?baslangic=2025/12&bitis=2026/02")));
        Assert.Equal(["Bilgi", "Özet", "Hizmet listesi"], dahil.Select(s => s.Ad));
        var hizmet = dahil[2].Satirlar;
        Assert.Equal("TC Kimlik No", hizmet[0][5]);
        Assert.Equal(6, hizmet.Count - 1);
        Assert.Contains(hizmet, s => s[6] == "Taseron0 Sentetik" && s[3] == "Evet");
        Assert.All(hizmet.Skip(1), s => Assert.Equal(11, s[5].Length));
        Assert.Equal(ana, hizmet[1][2]); // sicil sırasıyla: ana işveren önce
        var ozet = dahil[1].Satirlar;
        Assert.Contains(ozet, s => s[2] == ana && s[4] == "2025/12" && s[5] == "2" && s[6] == "60");

        var haric = Sayfalar(await yonetici.GetByteArrayAsync(U("/api/v1/tesvik/hizmet-listesi.xlsx?baslangic=2025/12&bitis=2026/02&altIsverenDahil=false")));
        Assert.Equal(4, haric[2].Satirlar.Count - 1);
        Assert.DoesNotContain(haric[2].Satirlar, s => s[3] == "Evet");

        Assert.Equal(HttpStatusCode.BadRequest, (await yonetici.GetAsync(U("/api/v1/tesvik/hizmet-listesi.xlsx?baslangic=2010/01&bitis=2026/11"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await yonetici.GetAsync(U("/api/v1/tesvik/hizmet-listesi.xlsx?baslangic=2026/05&bitis=2026/01"))).StatusCode);
    }

    /// <summary>xlsx'i bağımsız olarak (XML) okur: sayfa adları ve hücre metinleri.</summary>
    private static List<(string Ad, List<string[]> Satirlar)> Sayfalar(byte[] xlsx)
    {
        XNamespace m = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        using var zip = new ZipArchive(new MemoryStream(xlsx), ZipArchiveMode.Read);
        XDocument Oku(string ad)
        {
            using var a = zip.GetEntry(ad)!.Open();
            return XDocument.Load(a);
        }

        var adlar = Oku("xl/workbook.xml").Descendants(m + "sheet").Select(s => (string)s.Attribute("name")!).ToList();
        var sonuc = adlar.Select((ad, i) => (ad, Oku($"xl/worksheets/sheet{i + 1}.xml").Descendants(m + "row")
            .Select(r => r.Elements(m + "c").Select(c => c.Element(m + "v")?.Value ?? string.Concat(c.Descendants(m + "t").Select(t => t.Value))).ToArray())
            .ToList())).ToList();
        return sonuc;
    }

    [Fact]
    public async Task Hatali_satir_varsa_hicbir_sey_kaydedilmez()
    {
        var (_, yonetici) = await KiraciVeYonetici(F);
        var siciller = new List<string>();
        await IsyeriOlustur(yonetici, 1, siciller);
        var csv = $"""
            {SentetikAphb.Baslik}
            {siciller[0]};2026/12;{SentetikAphb.Tc(new Random(1))};A;Sentetik;1;05510;30;33.030,00;01.01.2025;01.01.1990;K;Hayır;Hayır;Hayır;Yok
            {siciller[0]};2026/12;12345678901;B;Sentetik;1;05510;30;33.030,00;01.01.2025;01.01.1990;K;Hayır;Hayır;Hayır;Yok
            """;
        var s = await Json(await Yukle(yonetici, "/api/v1/tesvik/aphb?kaydet=true", csv, "aphb.csv"));
        Assert.False(s.GetProperty("kaydedildi").GetBoolean());
        Assert.Equal(1, s.GetProperty("hataliSatir").GetInt32());
        Assert.Contains("TC", s.GetProperty("hatalar")[0].GetProperty("mesaj").GetString(), StringComparison.Ordinal);
        Assert.Equal(3, s.GetProperty("hatalar")[0].GetProperty("satirNo").GetInt32());
    }

    [Fact]
    public async Task Katalog_kaldirilan_tesvikleri_yururlukte_gostermez_parametre_yalniz_super_ekler()
    {
        var (_, yonetici) = await KiraciVeYonetici(F);
        var katalog = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/mevzuat/tesvikler"));
        var t6661 = katalog.EnumerateArray().First(x => x.GetProperty("kod").GetString() == "06661");
        Assert.False(t6661.GetProperty("yururlukte").GetBoolean());
        Assert.Equal("Kaldirildi", t6661.GetProperty("dogrulama").GetString());
        Assert.True(katalog.EnumerateArray().First(x => x.GetProperty("kod").GetString() == "06111").GetProperty("yururlukte").GetBoolean());

        var yeni = new { anahtar = "ASGARI_UCRET_BRUT_AYLIK", baslangic = "2027-01-01", deger = 40000m, dogrulama = "Dogrulanmadi" };
        Assert.Equal(HttpStatusCode.Forbidden, (await yonetici.PostAsJsonAsync(U("/api/v1/mevzuat/parametreler"), yeni)).StatusCode);
    }

    /// <summary>
    /// 10.000 sentetik personel, 50 işyeri, 7 dönem (70.000 APHB satırı): içe aktarma ve analiz süresi.
    /// Varsayılan test çalıştırmasında atlanır; <c>DORUK_PERFORMANS=1</c> ile çalışır.
    /// </summary>
    [PerformansFact]
    public async Task Performans_10000_sentetik_personel()
    {
        var (_, yonetici) = await KiraciVeYonetici(F);
        var siciller = new List<string>();
        await IsyeriOlustur(yonetici, 50, siciller);
        var r = new Random(7);
        var sure = Stopwatch.StartNew();
        var toplamSatir = 0;
        for (var parca = 0; parca < 5; parca++)
        {
            var sb = new StringBuilder(SentetikAphb.Baslik + "\n");
            foreach (var sicil in siciller.Skip(parca * 10).Take(10))
            {
                var kisiler = Enumerable.Range(0, 200).Select(i => new SentetikAphb.Kisi(
                    SentetikAphb.Tc(r), $"P{i}", i < 180 ? new DateOnly(2024, 1 + (i % 12), 1) : new DateOnly(2026, 12, 1),
                    new DateOnly(1970 + (i % 35), 1 + (i % 12), 1), i % 3 == 0 ? "K" : "E", i % 40 == 0, i >= 180, i % 5 == 0 ? "00000" : "05510",
                    33030m + (i * 750m))).ToList();
                SentetikAphb.Yaz(sb, sicil, kisiler, 2026, 6, 12);
            }

            toplamSatir += sb.ToString().Count(c => c == '\n') - 1;
            var y = await Yukle(yonetici, "/api/v1/tesvik/aphb?kaydet=true", sb.ToString(), "aphb.csv");
            var j = await Json(y);
            Assert.True(j.GetProperty("kaydedildi").GetBoolean(), j.GetRawText()[..Math.Min(500, j.GetRawText().Length)]);
        }

        var iceAktarma = sure.Elapsed;
        foreach (var sicil in siciller)
        {
            await yonetici.PutAsJsonAsync(U($"/api/v1/tesvik/isyerleri/{await IsyeriId(yonetici, sicil)}/profil"), TamProfil);
        }

        sure.Restart();
        var analiz = await Json(await yonetici.PostAsJsonAsync(U("/api/v1/tesvik/analizler"), new { donem = "2026/12" }));
        var analizSuresi = sure.Elapsed;
        sure.Restart();
        var rapor = await yonetici.GetFromJsonAsync<JsonElement>(U("/api/v1/tesvik/rapor?boyut=100"));
        var raporSuresi = sure.Elapsed;
        sure.Restart();
        var csv = await yonetici.GetByteArrayAsync(U("/api/v1/tesvik/rapor.csv"));
        var csvSuresi = sure.Elapsed;
        sure.Restart();
        var xlsx = await yonetici.GetByteArrayAsync(U("/api/v1/tesvik/hizmet-listesi.xlsx?baslangic=2026/01&bitis=2026/12"));
        var xlsxSuresi = sure.Elapsed;

        Assert.Equal(10_000, analiz.GetProperty("personelSayisi").GetInt32());
        Assert.Equal(10_000, rapor.GetProperty("toplam").GetInt32());
        cikti.WriteLine($"APHB satırı: {toplamSatir:N0}; içe aktarma: {iceAktarma.TotalSeconds:N1} sn");
        cikti.WriteLine($"Analiz (10.000 personel, 50 işyeri): {analizSuresi.TotalSeconds:N1} sn (motor ölçümü {analiz.GetProperty("sureMs").GetInt32():N0} ms)");
        cikti.WriteLine($"Hizmet listesi Excel ({xlsx.Length / 1024:N0} KB, {toplamSatir:N0} satır): {xlsxSuresi.TotalSeconds:N1} sn");
        cikti.WriteLine($"Rapor ilk sayfa: {raporSuresi.TotalMilliseconds:N0} ms; CSV ({csv.Length / 1024:N0} KB): {csvSuresi.TotalSeconds:N1} sn");
        cikti.WriteLine($"Uygun (ilave kazançlı): {analiz.GetProperty("uygunSayisi").GetInt32():N0}; kontrol bekleyen: {analiz.GetProperty("kontrolBekleyen").GetInt32():N0}; " +
            $"kaçırılan: {analiz.GetProperty("kacirilanToplam").GetDecimal():N2} TL");
        Assert.True(analizSuresi < TimeSpan.FromSeconds(120), $"Analiz çok yavaş: {analizSuresi}");
    }
}

/// <summary><c>DORUK_PERFORMANS=1</c> tanımlıysa çalışır (uzun süren performans testleri).</summary>
public sealed class PerformansFactAttribute : FactAttribute
{
    public PerformansFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("DORUK_PERFORMANS") != "1")
        {
            Skip = "Performans testi: DORUK_PERFORMANS=1 ile çalıştırın.";
        }
    }
}
