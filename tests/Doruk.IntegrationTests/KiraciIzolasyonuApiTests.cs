using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Doruk.Infrastructure.Kimlik;

namespace Doruk.IntegrationTests;

/// <summary>
/// "A kiracısı B'nin verisini göremez" testleri, API üzerinden ve gerçek PostgreSQL ile.
/// Tüm sicil ve vergi numaraları sahtedir.
/// </summary>
[Collection(PostgresTestGrubu.Ad)]
public sealed class KiraciIzolasyonuApiTests(PostgresFixture pg) : IAsyncLifetime, IDisposable
{
    private readonly DorukApiFactory _factory = new(pg);
    private Kurulum _a = null!;
    private Kurulum _b = null!;

    private sealed record Kurulum(Guid TenantId, Guid SirketId, Guid IsyeriId, HttpClient Yonetici, HttpClient Goruntuleyici);

    public async Task InitializeAsync()
    {
        var super = _factory.Istemci(null, Roller.SuperYonetici);
        _a = await KiraciKur(super, "A Mali Müşavirlik", "21234010212345670060123000");
        _b = await KiraciKur(super, "B Şirketler Grubu", "21234010276543210340145000");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Listeler_yalnizca_kendi_kiracisinin_kayitlarini_doner()
    {
        var isyerleri = await Liste(_a.Yonetici, "/api/v1/isyerleri");
        var sirketler = await Liste(_a.Yonetici, "/api/v1/sirketler");
        var kiracilar = await Liste(_a.Yonetici, "/api/v1/kiracilar");

        Assert.Equal([_a.IsyeriId], isyerleri);
        Assert.Equal([_a.SirketId], sirketler);
        Assert.Equal([_a.TenantId], kiracilar);
    }

    [Fact]
    public async Task Baska_kiracinin_kaydi_okunamaz_ve_degistirilemez()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _a.Yonetici.GetAsync(U($"/api/v1/isyerleri/{_b.IsyeriId}"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _a.Yonetici.GetAsync(U($"/api/v1/sirketler/{_b.SirketId}"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _a.Yonetici.GetAsync(U($"/api/v1/kiracilar/{_b.TenantId}"))).StatusCode);

        var put = await _a.Yonetici.PutAsJsonAsync(U($"/api/v1/isyerleri/{_b.IsyeriId}"),
            new { sicilNo = "21234010276543210340145000", unvan = "Ele geçirildi", aktif = true, surum = 0 });
        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);

        var bIsyeri = await _b.Yonetici.GetFromJsonAsync<JsonElement>(U($"/api/v1/isyerleri/{_b.IsyeriId}"));
        Assert.NotEqual("Ele geçirildi", bIsyeri.GetProperty("unvan").GetString());
    }

    [Fact]
    public async Task Baska_kiracinin_sirketine_isyeri_eklenemez()
    {
        var yanit = await _a.Yonetici.PostAsJsonAsync(U("/api/v1/isyerleri"),
            new { sirketId = _b.SirketId, sicilNo = "21234010299999990340145000", unvan = "Sızma denemesi" });

        Assert.Equal(HttpStatusCode.NotFound, yanit.StatusCode);
    }

    [Fact]
    public async Task Ayni_sicil_farkli_kiracilarda_olabilir_ayni_kiracida_olamaz()
    {
        var bSirket = await Olustur(_b.Yonetici, "/api/v1/sirketler", new { unvan = "B İkinci", vergiNo = "2222222222" });
        var digerKiracida = await _b.Yonetici.PostAsJsonAsync(U("/api/v1/isyerleri"),
            new { sirketId = bSirket, sicilNo = "21234010212345670060123000", unvan = "A ile aynı sicil" });
        var ayniKiracida = await _a.Yonetici.PostAsJsonAsync(U("/api/v1/isyerleri"),
            new { sirketId = _a.SirketId, sicilNo = "2 1234 01 02 1234567 006 01 23 000", unvan = "Tekrar" });

        Assert.Equal(HttpStatusCode.Created, digerKiracida.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, ayniKiracida.StatusCode);
    }

    [Fact]
    public async Task Yetkiler_rol_ve_kiraciya_gore_uygulanir()
    {
        var anonim = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonim.GetAsync(U("/api/v1/isyerleri"))).StatusCode);

        var kiraciOlustur = await _a.Yonetici.PostAsJsonAsync(U("/api/v1/kiracilar"), new { ad = "Yetkisiz", tip = "Diger" });
        Assert.Equal(HttpStatusCode.Forbidden, kiraciOlustur.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await _a.Goruntuleyici.GetAsync(U("/api/v1/isyerleri"))).StatusCode);
        var goruntuleyiciYazma = await _a.Goruntuleyici.PostAsJsonAsync(U("/api/v1/sirketler"), new { unvan = "X", vergiNo = "3333333333" });
        Assert.Equal(HttpStatusCode.Forbidden, goruntuleyiciYazma.StatusCode);

        var kiracisizYonetici = _factory.Istemci(null, Roller.KiraciYoneticisi);
        Assert.Equal(HttpStatusCode.Forbidden, (await kiracisizYonetici.GetAsync(U("/api/v1/isyerleri"))).StatusCode);
    }

    [Fact]
    public async Task Eski_surumle_guncelleme_cakisma_doner()
    {
        var w = await _a.Yonetici.GetFromJsonAsync<JsonElement>(U($"/api/v1/isyerleri/{_a.IsyeriId}"));
        var surum = w.GetProperty("surum").GetUInt32();
        var govde = new { sicilNo = w.GetProperty("sicil").GetProperty("sicilNo").GetString(), unvan = "Yeni unvan", aktif = true, surum };

        var ilk = await _a.Yonetici.PutAsJsonAsync(U($"/api/v1/isyerleri/{_a.IsyeriId}"), govde);
        var ikinci = await _a.Yonetici.PutAsJsonAsync(U($"/api/v1/isyerleri/{_a.IsyeriId}"), govde);

        Assert.Equal(HttpStatusCode.OK, ilk.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, ikinci.StatusCode);
    }

    [Fact]
    public async Task Gecersiz_sicil_turkce_problem_yaniti_doner()
    {
        var yanit = await _a.Yonetici.PostAsJsonAsync(U("/api/v1/isyerleri"),
            new { sirketId = _a.SirketId, sicilNo = "12345", unvan = "Hatalı" });

        Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
        Assert.Equal("application/problem+json", yanit.Content.Headers.ContentType?.MediaType);
        var problem = await yanit.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("26 haneli", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Taseron_sicili_alt_isveren_olarak_isaretlenir()
    {
        var id = await Olustur(_a.Yonetici, "/api/v1/isyerleri",
            new { sirketId = _a.SirketId, sicilNo = "21234010212345670060123007", unvan = "Taşeron şantiye" });
        var w = await _a.Yonetici.GetFromJsonAsync<JsonElement>(U($"/api/v1/isyerleri/{id}"));

        Assert.True(w.GetProperty("altIsverenMi").GetBoolean());
        Assert.Equal("007", w.GetProperty("sicil").GetProperty("altIsverenNo").GetString());
    }

    private async Task<Kurulum> KiraciKur(HttpClient super, string ad, string sicil)
    {
        var tenantId = await Olustur(super, "/api/v1/kiracilar", new { ad, tip = "MaliMusavirBurosu" });
        var yonetici = _factory.Istemci(tenantId, Roller.KiraciYoneticisi);
        var sirketId = await Olustur(yonetici, "/api/v1/sirketler",
            new { unvan = $"{ad} Ltd.", vergiNo = Random.Shared.NextInt64(1_000_000_000, 9_999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture) });
        var isyeriId = await Olustur(yonetici, "/api/v1/isyerleri", new { sirketId, sicilNo = sicil, unvan = $"{ad} Merkez" });
        return new Kurulum(tenantId, sirketId, isyeriId, yonetici, _factory.Istemci(tenantId, Roller.Goruntuleyici));
    }

    private static async Task<Guid> Olustur(HttpClient c, string yol, object govde)
    {
        var yanit = await c.PostAsJsonAsync(U(yol), govde);
        Assert.True(yanit.StatusCode == HttpStatusCode.Created, $"{yol}: {(int)yanit.StatusCode} {await yanit.Content.ReadAsStringAsync()}");
        return (await yanit.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<Guid[]> Liste(HttpClient c, string yol)
    {
        var sayfa = await c.GetFromJsonAsync<JsonElement>(U(yol));
        return sayfa.GetProperty("kayitlar").EnumerateArray().Select(e => e.GetProperty("id").GetGuid()).ToArray();
    }

    private static Uri U(string yol) => new(yol, UriKind.Relative);
}
