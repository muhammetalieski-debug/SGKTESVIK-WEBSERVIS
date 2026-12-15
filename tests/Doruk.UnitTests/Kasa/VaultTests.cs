using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Doruk.Application.Kasa;
using Doruk.Infrastructure.Kasa;

namespace Doruk.UnitTests.Kasa;

/// <summary>Gerçek bir Vault sunucusuna karşı (CI'da dev modunda servis). Transit motoru yoksa açılır.</summary>
public sealed class VaultTests : IAsyncLifetime, IDisposable
{
    private readonly string _anahtarAdi = "doruk-test-" + Guid.NewGuid().ToString("N")[..8];
    private HttpClient? _http;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrEmpty(VaultOrtami.Adres))
        {
            return;
        }

        _http = new HttpClient { BaseAddress = new Uri(VaultOrtami.Adres.TrimEnd('/') + "/") };
        using var yonetim = Yonetim();
        // Zaten bağlıysa 400 döner; önemli değil.
        using var _ = await yonetim.PostAsJsonAsync("v1/sys/mounts/transit", new { type = "transit" });
        using var k = await yonetim.PostAsync($"v1/transit/keys/{_anahtarAdi}", null);
        k.EnsureSuccessStatusCode();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _http?.Dispose();

    [VaultFact]
    public async Task Vault_sarar_acar_ve_ana_anahtar_yenilenince_yeniden_sarar()
    {
        using var kasa = Kasa(VaultOrtami.Token);
        var dek = RandomNumberGenerator.GetBytes(32);

        var sarili = await kasa.SarAsync(dek, default);
        Assert.StartsWith("vault:v1:", Encoding.ASCII.GetString(sarili), StringComparison.Ordinal);
        Assert.Equal(dek, await kasa.AcAsync(sarili, default));

        using (var yonetim = Yonetim())
        using (var r = await yonetim.PostAsync($"v1/transit/keys/{_anahtarAdi}/rotate", null))
        {
            r.EnsureSuccessStatusCode();
        }

        var yeni = await kasa.YenidenSarAsync(sarili, default);
        Assert.StartsWith("vault:v2:", Encoding.ASCII.GetString(yeni), StringComparison.Ordinal);
        Assert.Equal(dek, await kasa.AcAsync(yeni, default));
    }

    [VaultFact]
    public async Task Gecersiz_belirtecte_anlasilir_hata_verir_ve_belirteci_sizdirmaz()
    {
        const string sahte = "gecersiz-belirtec-123";
        using var kasa = Kasa(sahte);

        var ex = await Assert.ThrowsAsync<GizliVeriException>(() => kasa.SarAsync(new byte[32], default));
        Assert.Contains("HTTP 403", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(sahte, ex.ToString(), StringComparison.Ordinal);
    }

    private VaultAnahtarKasasi Kasa(string? token) =>
        new(_http!, new VaultSecenekleri { Adres = VaultOrtami.Adres, AnahtarAdi = _anahtarAdi, Token = token }, TimeProvider.System);

    private HttpClient Yonetim()
    {
        var c = new HttpClient { BaseAddress = _http!.BaseAddress };
        c.DefaultRequestHeaders.Add("X-Vault-Token", VaultOrtami.Token);
        return c;
    }
}
