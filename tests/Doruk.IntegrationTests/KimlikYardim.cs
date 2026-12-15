using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Doruk.Infrastructure.Kimlik;

namespace Doruk.IntegrationTests;

/// <summary>Gerçek kimlik akışıyla çalışan testlerin ortak yardımcıları.</summary>
internal static class KimlikYardim
{
    public const string SuperParola = "Kalici-Super-Parola-1";
    public const string Parola = "Kullanici-Parola-2026";

    /// <summary>İlk süper yönetici geçici parolayla oluşur; koleksiyondaki ilk test sınıfı kalıcı parolaya çevirir.</summary>
    public static async Task HazirlaAsync(KimlikFactory factory)
    {
        var c = factory.Tarayici();
        var ilk = await Giris(c, KimlikFactory.SuperEposta, KimlikFactory.SuperGeciciParola);
        if (ilk.StatusCode == HttpStatusCode.OK)
        {
            Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync(U("/api/v1/auth/parola-degistir"),
                new { mevcutParola = KimlikFactory.SuperGeciciParola, yeniParola = SuperParola })).StatusCode);
        }
    }


    public static async Task<(Guid TenantId, HttpClient Yonetici)> KiraciVeYonetici(KimlikFactory factory, bool totpZorunlu = false)
    {
        var super = factory.Tarayici();
        Assert.Equal(HttpStatusCode.OK, (await Giris(super, KimlikFactory.SuperEposta, SuperParola)).StatusCode);
        var tenantId = await Olustur(super, "/api/v1/kiracilar", new { ad = $"Kiracı {Guid.NewGuid():N}"[..20], tip = "MaliMusavirBurosu", totpZorunlu });
        var eposta = $"yonetici-{Guid.NewGuid():N}@kiraci.test";
        await Olustur(super, "/api/v1/kullanicilar",
            new { eposta, adSoyad = "Kiracı Yöneticisi", roller = new[] { Roller.KiraciYoneticisi }, geciciParola = Parola, kiraciId = tenantId });

        var yonetici = factory.Tarayici();
        await Giris(yonetici, eposta, Parola);
        await ParolaDegistir(yonetici, Parola, "Yonetici-Kalici-Parola1");
        if (totpZorunlu)
        {
            var anahtar = (await Json(await yonetici.PostAsync(U("/api/v1/auth/totp/kurulum"), null))).GetProperty("paylasilanAnahtar").GetString()!;
            await yonetici.PostAsJsonAsync(U("/api/v1/auth/totp/etkinlestir"), new { kod = Totp.Kod(anahtar) });
        }

        return (tenantId, yonetici);
    }

    public static Task<Guid> KullaniciOlustur(HttpClient yonetici, string eposta, string rol) =>
        Olustur(yonetici, "/api/v1/kullanicilar", new { eposta, adSoyad = "Test Kullanıcı", roller = new[] { rol }, geciciParola = Parola });

    public static Task<HttpResponseMessage> Giris(HttpClient c, string eposta, string parola) =>
        c.PostAsJsonAsync(U("/api/v1/auth/giris"), new { eposta, parola });

    public static async Task ParolaDegistir(HttpClient c, string eski, string yeni)
    {
        var yanit = await c.PostAsJsonAsync(U("/api/v1/auth/parola-degistir"), new { mevcutParola = eski, yeniParola = yeni });
        Assert.True(yanit.StatusCode == HttpStatusCode.NoContent, await yanit.Content.ReadAsStringAsync());
    }

    public static async Task<Guid> Olustur(HttpClient c, string yol, object govde)
    {
        var yanit = await c.PostAsJsonAsync(U(yol), govde);
        Assert.True(yanit.StatusCode == HttpStatusCode.Created, $"{yol}: {(int)yanit.StatusCode} {await yanit.Content.ReadAsStringAsync()}");
        return (await yanit.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    public static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    public static string VergiNo() => Random.Shared.NextInt64(1_000_000_000, 9_999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static string Sicil() =>
        "2123401" + "02" + Random.Shared.Next(1_000_000, 9_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture) + "0060123000";

    public static Uri U(string yol) => new(yol, UriKind.Relative);
}
